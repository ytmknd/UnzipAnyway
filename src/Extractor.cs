using System.Text;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace UnzipAnyway;

/// <summary>
/// Explorer の標準 zip 展開が失敗するケース（長いファイル名・文字コード・Windows で使えない文字・
/// パスワード付き（ZipCrypto / AES））に対応して展開する。
/// </summary>
public static class Extractor
{
    private static readonly Encoding Utf8Strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
    private static readonly Encoding ShiftJis = GetShiftJis();

    private static Encoding GetShiftJis()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(932);
    }

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public sealed record Result(string Destination, int Files, List<string> Warnings);

    /// <summary>パスワード入力を求める。引数は直前のパスワードが違っていたか。null でキャンセル。</summary>
    public delegate string? PasswordPrompt(bool retry);

    /// <summary>zip を zip と同じフォルダに展開し、展開先フォルダを返す。</summary>
    /// <param name="knownPasswords">先に試すパスワード（コマンドライン指定や、このセッションで入力済みのもの）</param>
    /// <param name="askPassword">パスワードを尋ねる。null なら尋ねずにエラーとする。</param>
    /// <param name="usedPassword">展開に使ったパスワード（暗号化されていなければ null）</param>
    public static Result Extract(string zipPath, Action<string>? log, IEnumerable<string> knownPasswords,
        PasswordPrompt? askPassword, out string? usedPassword)
    {
        var warnings = new List<string>();
        void Warn(string m) { warnings.Add(m); log?.Invoke("  ⚠ " + m); }

        var nameEncoding = DetectEncoding(zipPath);
        log?.Invoke($"ファイル名の文字コード: {(nameEncoding == null ? "UTF-8 (フラグ指定)" : nameEncoding.WebName)}");

        using var archive = OpenArchive(zipPath, nameEncoding ?? Encoding.UTF8, knownPasswords, askPassword, log, out usedPassword);

        var entries = archive.Entries
            .Where(e => !string.IsNullOrEmpty(e.Key))
            .Select(e => (Entry: e, Parts: SplitPath(e.Key!), IsDir: e.IsDirectory || e.Key!.EndsWith('/') || e.Key.EndsWith('\\')))
            .Where(x => x.Parts.Length > 0)
            .ToList();

        // 全エントリが 1 つのフォルダ配下にある場合、そのフォルダを展開先とし二重フォルダを避ける（パス短縮）
        string zipDir = Path.GetDirectoryName(Path.GetFullPath(zipPath))!;
        string rootName;
        int skip = 0;
        var firstParts = entries.Select(x => x.Parts[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool singleRoot = firstParts.Count == 1 && entries.All(x => x.Parts.Length > 1 || x.IsDir);
        if (singleRoot)
        {
            rootName = SanitizeName(firstParts[0]);
            skip = 1;
        }
        else
        {
            rootName = SanitizeName(Path.GetFileNameWithoutExtension(zipPath));
        }

        string dest = UniquePath(Path.Combine(zipDir, rootName));
        Directory.CreateDirectory(dest);
        log?.Invoke($"展開先: {dest}");

        int count = 0;
        foreach (var (entry, parts, isDir) in entries)
        {
            var rel = parts.Skip(skip).Select(SanitizeName).ToArray();
            if (rel.Length == 0) continue;

            string target = Path.GetFullPath(Path.Combine(dest, Path.Combine(rel)));
            if (!target.StartsWith(dest + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                Warn($"不正なパスのためスキップ: {entry.Key}");
                continue;
            }

            if (isDir)
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target))
            {
                target = UniquePath(target);
                Warn($"同名ファイルがあるため名前を変更: {Path.GetFileName(target)}");
            }

            try
            {
                using (var output = File.Create(target))
                {
                    CopyVerified(entry, output);
                }
                if (entry.LastModifiedTime is DateTime t)
                {
                    try { File.SetLastWriteTime(target, t); } catch { }
                }
                count++;
                string shown = Path.GetRelativePath(dest, target);
                log?.Invoke($"  {shown}");
                if (target.Length >= 260)
                    Warn($"パスが 260 文字以上です（アプリによっては開けない可能性）: {shown}");
            }
            catch (Exception ex)
            {
                Warn($"展開できません（{ex.Message}）: {entry.Key}");
                TryDelete(target);
            }
        }

        return new Result(dest, count, warnings);
    }

    /// <summary>
    /// zip を開く。暗号化されたエントリがあれば、正しいパスワードが見つかるまで候補・入力を試す。
    /// 日本語などを含むパスワードは UTF-8 と Shift_JIS の両方のバイト列で試す。
    /// </summary>
    private static IArchive OpenArchive(string zipPath, Encoding nameEncoding, IEnumerable<string> knownPasswords,
        PasswordPrompt? askPassword, Action<string>? log, out string? usedPassword)
    {
        // passwordEncoding が null ならパスワード文字列をそのまま渡す（AES は常に UTF-8 で扱われる）。
        // ZipCrypto は ArchiveEncoding.Password に Shift_JIS を指定しても効かないため、目的のバイト列を
        // Latin-1 で 1 バイト = 1 文字に写した文字列として渡し、バイト列をそのまま使わせる。
        IArchive Open(string? password, Encoding? passwordEncoding) =>
            ZipArchive.OpenArchive(zipPath, new ReaderOptions
            {
                Password = password == null || passwordEncoding == null
                    ? password
                    : Encoding.Latin1.GetString(passwordEncoding.GetBytes(password)),
                ArchiveEncoding = new ArchiveEncoding
                {
                    Default = nameEncoding,
                    Password = passwordEncoding == null ? Encoding.UTF8 : Encoding.Latin1,
                },
            });

        usedPassword = null;
        var archive = Open(null, Encoding.UTF8);
        var probe = archive.Entries
            .Where(e => e.IsEncrypted && !e.IsDirectory)
            .MinBy(e => e.CompressedSize);
        if (probe == null) return archive;
        string probeKey = probe.Key!;
        archive.Dispose();

        log?.Invoke("パスワードで保護されています");

        bool TryPassword(string password, out IArchive? opened)
        {
            foreach (var enc in PasswordEncodings(password))
            {
                var a = Open(password, enc);
                try
                {
                    CopyVerified(a.Entries.First(e => e.Key == probeKey), Stream.Null);
                    opened = a;
                    return true;
                }
                catch
                {
                    a.Dispose();
                }
            }
            opened = null;
            return false;
        }

        var candidates = knownPasswords.Distinct().ToList();
        foreach (var password in candidates)
        {
            if (TryPassword(password, out var opened))
            {
                usedPassword = password;
                return opened!;
            }
        }

        if (askPassword == null)
            throw new InvalidOperationException(candidates.Count == 0
                ? "パスワードが必要です（--password で指定してください）。"
                : "パスワードが違います。");

        bool retry = false;
        while (true)
        {
            string password = askPassword(retry) ?? throw new OperationCanceledException("パスワード入力がキャンセルされました。");
            if (TryPassword(password, out var opened))
            {
                usedPassword = password;
                return opened!;
            }
            log?.Invoke("  パスワードが違います");
            retry = true;
        }
    }

    /// <summary>パスワードのバイト列化の候補。null は「ライブラリ既定（UTF-8）のまま」。</summary>
    private static IEnumerable<Encoding?> PasswordEncodings(string password)
    {
        yield return null;
        if (password.Any(c => c >= 0x80))
        {
            yield return Encoding.UTF8;
            yield return ShiftJis;
        }
    }

    /// <summary>エントリの中身を書き出し、CRC が記録されていれば照合する（パスワード違い・破損の検出）。</summary>
    private static void CopyVerified(IArchiveEntry entry, Stream output)
    {
        using var input = entry.OpenEntryStream();
        var crc = new Crc32();
        var buffer = new byte[81920];
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            crc.Append(buffer.AsSpan(0, n));
            output.Write(buffer, 0, n);
        }
        // AES (AE-2) では CRC は 0 で記録され、代わりに認証コードで検証される
        if (entry.Crc != 0 && crc.Value != (uint)entry.Crc)
            throw new InvalidDataException("CRC が一致しません");
    }

    /// <summary>
    /// 汎用フラグ bit11 (UTF-8) が立っていないエントリ名が UTF-8 として正しいかを見て、
    /// UTF-8 か Shift_JIS かを判定する。全エントリが UTF-8 フラグ付きなら null。
    /// </summary>
    private static Encoding? DetectEncoding(string zipPath)
    {
        var names = ReadRawNames(zipPath);
        var unflagged = names.Where(n => !n.Utf8Flag).Select(n => n.Bytes).ToList();
        if (unflagged.Count == 0) return null;
        if (unflagged.All(b => b.All(x => x < 0x80))) return Encoding.UTF8;
        try
        {
            foreach (var b in unflagged) Utf8Strict.GetString(b);
            return Encoding.UTF8;
        }
        catch (DecoderFallbackException)
        {
            return ShiftJis;
        }
    }

    /// <summary>セントラルディレクトリからファイル名の生バイト列を読む。</summary>
    private static List<(byte[] Bytes, bool Utf8Flag)> ReadRawNames(string zipPath)
    {
        var result = new List<(byte[], bool)>();
        using var fs = File.OpenRead(zipPath);

        // End of central directory を末尾（最大 64KB のコメント分）から探す
        int tailLen = (int)Math.Min(fs.Length, 22 + 65535);
        var tail = new byte[tailLen];
        fs.Seek(-tailLen, SeekOrigin.End);
        fs.ReadExactly(tail);
        int eocd = -1;
        for (int i = tailLen - 22; i >= 0; i--)
        {
            if (tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) { eocd = i; break; }
        }
        if (eocd < 0) return result;
        long cdSize = BitConverter.ToUInt32(tail, eocd + 12);
        long cdOffset = BitConverter.ToUInt32(tail, eocd + 16);
        // ZIP64 など値が収まらない場合は判定を諦める（ライブラリの既定に任せる）
        if (cdOffset == 0xFFFFFFFF || cdSize == 0xFFFFFFFF || cdOffset + cdSize > fs.Length) return result;

        var data = new byte[cdSize];
        fs.Seek(cdOffset, SeekOrigin.Begin);
        fs.ReadExactly(data);
        int p = 0;
        while (p + 46 <= data.Length && BitConverter.ToUInt32(data, p) == 0x02014b50)
        {
            ushort flags = BitConverter.ToUInt16(data, p + 8);
            int nameLen = BitConverter.ToUInt16(data, p + 28);
            int extraLen = BitConverter.ToUInt16(data, p + 30);
            int commentLen = BitConverter.ToUInt16(data, p + 32);
            if (p + 46 + nameLen > data.Length) break;
            result.Add((data.AsSpan(p + 46, nameLen).ToArray(), (flags & 0x800) != 0));
            p += 46 + nameLen + extraLen + commentLen;
        }
        return result;
    }

    private static string[] SplitPath(string fullName) =>
        fullName.Split('/', '\\')
            .Where(s => s.Length > 0 && s != "." && s != "..")
            .ToArray();

    /// <summary>Windows のファイル名として使えない文字・名前を置き換える。</summary>
    public static string SanitizeName(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            sb.Append(c switch
            {
                '<' => '＜', '>' => '＞', ':' => '：', '"' => '”', '|' => '｜', '?' => '？', '*' => '＊',
                _ when c < 0x20 => '_',
                _ => c,
            });
        }
        string s = sb.ToString().TrimEnd(' ', '.');
        if (s.Length == 0) s = "_";
        string stem = s.Split('.')[0];
        if (ReservedNames.Contains(stem)) s = "_" + s;
        return s;
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!;
        string ext = Directory.Exists(path) ? "" : Path.GetExtension(path);
        string stem = ext.Length > 0 ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
        for (int i = 2; ; i++)
        {
            string candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    /// <summary>CRC-32 (ISO-HDLC, zip と同じ多項式)。</summary>
    private sealed class Crc32
    {
        private static readonly uint[] Table = BuildTable();
        private uint _crc = 0xFFFFFFFF;

        public uint Value => ~_crc;

        public void Append(ReadOnlySpan<byte> data)
        {
            uint c = _crc;
            foreach (byte b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
            _crc = c;
        }

        private static uint[] BuildTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }
    }
}

namespace UnzipAnyway;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // コンソール用: UnzipAnyway.exe --cli [--password <pw>]... a.zip b.zip
        if (args.Length > 0 && args[0] == "--cli")
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }
            var passwords = new List<string>();
            var files = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--password")
                {
                    if (++i >= args.Length)
                    {
                        Console.Error.WriteLine("エラー: --password の後にパスワードを指定してください");
                        return 2;
                    }
                    passwords.Add(args[i]);
                }
                else
                {
                    files.Add(args[i]);
                }
            }

            int rc = 0;
            foreach (var f in files)
            {
                try
                {
                    var r = Extractor.Extract(f, Console.WriteLine, passwords, null, out _);
                    Console.WriteLine($"完了: {r.Files} ファイル -> {r.Destination}");
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"エラー: {f}: {ex.Message}");
                    rc = 1;
                }
            }
            return rc;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args));
        return 0;
    }
}

using System.Text;

// Genererade filer skrivs med LF-radslut (som .gitattributes/.editorconfig kräver) och UTF-8 utan BOM,
// oavsett plattform. StringBuilder.AppendLine ger CRLF på Windows medan AI-svar och utdrag har LF.
internal static class TextFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string ToLf(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    public static void Write(string path, string text) =>
        File.WriteAllText(path, ToLf(text), Utf8NoBom);

    public static Task WriteAsync(string path, string text, CancellationToken ct = default) =>
        File.WriteAllTextAsync(path, ToLf(text), Utf8NoBom, ct);
}

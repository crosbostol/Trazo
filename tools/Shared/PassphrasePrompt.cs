using System.Text;

namespace Trazo.Backup;

internal static class PassphrasePrompt
{
    internal static byte[] Read(string prompt, Func<ConsoleKeyInfo> read, TextWriter output)
    {
        output.WriteLine(prompt);
        var input = new char[1024];
        int length = 0;
        try
        {
            while (true)
            {
                var key = read();
                if (key.Key == ConsoleKey.Enter) break;
                if (key.Key == ConsoleKey.Escape || key.KeyChar == '\u0003') throw new OperationCanceledException();
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (length > 0) length--;
                    continue;
                }
                if (key.KeyChar == '\0') continue;
                if (char.IsControl(key.KeyChar) || length == input.Length) throw new ArgumentException();
                input[length++] = key.KeyChar;
            }
            var utf8 = new UTF8Encoding(false, true);
            if (utf8.GetByteCount(input, 0, length) is < 16 or > 1024 ||
                input.AsSpan(0, length).IsWhiteSpace()) throw new ArgumentException();
            return utf8.GetBytes(input, 0, length);
        }
        finally { Array.Clear(input); }
    }
}

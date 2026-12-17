using System.Text;

namespace WinProvision.Core.Process;

/// <summary>Acumula linhas até um teto de caracteres, descartando as mais antigas (os erros ficam no final).</summary>
internal sealed class BoundedTextBuffer(int maxChars)
{
    private readonly Queue<string> _lines = new();
    private int _length;

    public void AppendLine(string line)
    {
        if (line.Length > maxChars)
            line = line[^maxChars..];

        _lines.Enqueue(line);
        _length += line.Length;
        while (_length > maxChars)
            _length -= _lines.Dequeue().Length;
    }

    public override string ToString()
    {
        var text = new StringBuilder(_length + _lines.Count * Environment.NewLine.Length);
        foreach (var line in _lines)
            text.AppendLine(line);
        return text.ToString();
    }
}

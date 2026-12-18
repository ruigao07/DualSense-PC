using System.Text;

namespace DualSensePcController.Core;

public sealed class TypingBuffer
{
    readonly StringBuilder word = new();

    public string Word => word.ToString();
    public int WordLength => word.Length;

    public void Type(string text)
    {
        foreach (var ch in text)
        {
            if (char.IsLetter(ch) || ch == '\'')
                word.Append(ch);
            else
                word.Clear();
        }
    }

    public void Backspace()
    {
        if (word.Length > 0)
            word.Length--;
    }

    public void ClearWord() => word.Clear();
}

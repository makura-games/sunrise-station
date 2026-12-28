using System.Text;

namespace Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;

internal sealed class JoinWindowHashBuilder
{
    private readonly StringBuilder _fields = new();

    public void AppendField(string? value)
    {
        var text = value ?? string.Empty;
        _fields.Append(text.Length);
        _fields.Append(':');
        _fields.Append(text);
        _fields.Append('|');
    }

    public string ComputeHash()
    {
        unchecked
        {
            var hash = 14695981039346656037UL;
            foreach (var c in _fields.ToString())
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }

            return hash.ToString("X16");
        }
    }
}

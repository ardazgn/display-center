using System.Globalization;
using System.Text;

namespace DisplayCenter.Core.Capabilities;

/// <summary>
/// Tolerant parser for MCCS capabilities strings. Real monitors drop parentheses and spaces and pad with
/// NULs, so bad input yields a partial result and never an exception. Parsing is iterative: deeply nested
/// junk cannot overflow the stack.
/// </summary>
public static class CapabilitiesParser
{
    public static MonitorCapabilities Parse(string? raw)
    {
        raw ??= string.Empty;
        var codes = new Dictionary<byte, List<ushort>>();
        string? model = null;
        string? version = null;

        var pending = new Stack<Node>();
        pending.Push(Tokenize(raw));
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Children is not { } children)
            {
                continue;
            }

            if (node.Is("vcp"))
            {
                ReadCodes(children, codes);
            }
            else if (node.Is("model"))
            {
                model ??= JoinText(children);
            }
            else if (node.Is("mccs_ver"))
            {
                version ??= JoinText(children);
            }

            // Sections are searched at any depth, because a missing ')' nests one inside another.
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }

        return new MonitorCapabilities
        {
            Model = model,
            MccsVersion = version,
            Codes = codes.ToDictionary(p => p.Key, p => (IReadOnlyList<ushort>)p.Value),
            Raw = raw,
        };
    }

    private static void ReadCodes(List<Node> tokens, Dictionary<byte, List<ushort>> codes)
    {
        foreach (var token in tokens)
        {
            // Codes may be written without spaces ("101214"), so split an even-length run into bytes.
            // A value list belongs to the last code of the run.
            if (token.Text.Length == 0 || (token.Text.Length % 2 != 0 && token.Text.Length != 1) || !IsHex(token.Text))
            {
                continue;
            }

            List<ushort>? values = null;
            foreach (var chunk in token.Text.Chunk(2))
            {
                byte code = byte.Parse(chunk, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (!codes.TryGetValue(code, out values))
                {
                    codes[code] = values = [];
                }
            }

            if (token.Children is not null && values is not null)
            {
                byte owner = byte.Parse(
                    token.Text.AsSpan(Math.Max(0, token.Text.Length - 2)),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
                ReadValues(owner, token.Children, values);
            }
        }
    }

    private static void ReadValues(byte code, List<Node> tokens, List<ushort> values)
    {
        // MCCS defines these as single bytes, so "0F11" there is two values written together.
        bool singleByte = code is Features.Vcp.InputSource or Features.Vcp.ColorPreset or Features.Vcp.AudioMute;
        foreach (var token in tokens)
        {
            if (token.Text.Length == 0 || !IsHex(token.Text))
            {
                continue;
            }

            int width = token.Text.Length <= (singleByte ? 2 : 4) ? token.Text.Length : 2;
            foreach (var chunk in token.Text.Chunk(width))
            {
                ushort value = ushort.Parse(chunk, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (!values.Contains(value))
                {
                    values.Add(value);
                }
            }
        }
    }

    private static bool IsHex(string text) => text.All(char.IsAsciiHexDigit);

    private static string? JoinText(List<Node> children)
    {
        string text = string.Join(' ', children.Select(c => c.Text).Where(t => t.Length > 0));
        return text.Length == 0 ? null : text;
    }

    private static Node Tokenize(string raw)
    {
        var root = new Node(string.Empty) { Children = [] };
        var open = new Stack<Node>();
        open.Push(root);
        var word = new StringBuilder();

        void Flush()
        {
            if (word.Length > 0)
            {
                open.Peek().Children!.Add(new Node(word.ToString()));
                word.Clear();
            }
        }

        foreach (char c in raw)
        {
            if (c == '(')
            {
                Flush();
                var siblings = open.Peek().Children!;
                var owner = siblings.Count > 0 && siblings[^1].Children is null ? siblings[^1] : null;
                if (owner is null)
                {
                    owner = new Node(string.Empty);
                    siblings.Add(owner);
                }

                owner.Children = [];
                open.Push(owner);
            }
            else if (c == ')')
            {
                Flush();
                if (open.Count > 1)
                {
                    open.Pop();
                }
            }
            else if (char.IsWhiteSpace(c) || char.IsControl(c) || c is ',' or ';')
            {
                Flush();
            }
            else
            {
                word.Append(c);
            }
        }

        Flush();
        return root;
    }

    private sealed class Node(string text)
    {
        public string Text { get; } = text;

        public List<Node>? Children { get; set; }

        public bool Is(string name) => Text.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}

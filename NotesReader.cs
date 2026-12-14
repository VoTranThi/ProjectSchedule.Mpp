using System.Globalization;
using System.Text;

namespace ProjectSchedule.Mpp;

internal static class NotesReader
{
    public static string Text(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return "";
        int end = bytes.IndexOf((byte)0);
        var rtf = Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
        if (!rtf.StartsWith(@"{\rtf", StringComparison.Ordinal)) return rtf;
        return new RtfTextExtractor(rtf).Extract();
    }

    private sealed class RtfTextExtractor
    {
        private static readonly Encoding DefaultRtfEncoding;

        /// <summary>Destinations whose content is never part of the visible text.</summary>
        private static readonly HashSet<string> HiddenDestinations = new(StringComparer.Ordinal)
        {
            "colortbl", "stylesheet", "info", "pict", "object", "fldinst", "listtable", "listoverridetable"
        };

        private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> HiddenLookup =
            HiddenDestinations.GetAlternateLookup<ReadOnlySpan<char>>();

        static RtfTextExtractor()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            DefaultRtfEncoding = Encoding.GetEncoding(1252);
        }

        private readonly record struct State(bool Hidden, int SkipCount, int Page, bool FontTable = false, int Font = -1);

        private readonly string rtf;
        private readonly StringBuilder text = new();
        private readonly Stack<State> stack = new();
        private readonly Dictionary<int, int> fontPages = new();
        private readonly byte[] hexByte = new byte[1];
        private readonly char[] decodedChars = new char[4];
        private State state = new(false, 1, 1252);
        private int skip;
        private int cachedCodePage = 1252;
        private Encoding cachedEncoding = DefaultRtfEncoding;
        private int pos;

        public RtfTextExtractor(string rtf) => this.rtf = rtf;

        public string Extract()
        {
            for (pos = 0; pos < rtf.Length; pos++)
            {
                char c = rtf[pos];
                if (c == '{') { stack.Push(state); continue; }
                if (c == '}') { if (stack.TryPop(out var old)) state = old; continue; }
                if (c is '\r' or '\n') continue;
                if (c != '\\') { Emit(c); continue; }
                if (++pos >= rtf.Length) break;
                ReadControl(rtf[pos]);
            }
            if (text.Length > 0 && text[^1] == '\n') text.Length--;
            return text.ToString();
        }

        private void Emit(char c)
        {
            if (skip > 0) skip--;
            else if (!state.Hidden) text.Append(c);
        }

        private void ReadControl(char c)
        {
            if (c == '*') { state = state with { Hidden = true }; return; }
            if (c == '\'' && pos + 2 < rtf.Length && byte.TryParse(rtf.AsSpan(pos + 1, 2), NumberStyles.HexNumber, null, out byte hex))
            {
                pos += 2;
                EmitHexByte(hex);
                return;
            }
            if (!char.IsAsciiLetter(c))
            {
                if (c is '\\' or '{' or '}') Emit(c);
                else if (c == '~') Emit('\u00a0');
                else if (c == '_') Emit('\u2011');
                return;
            }
            ReadWord();
        }

        private void EmitHexByte(byte hex)
        {
            hexByte[0] = hex;
            int codePage = fontPages.GetValueOrDefault(state.Font, state.Page);
            if (codePage != cachedCodePage)
            {
                cachedCodePage = codePage;
                cachedEncoding = GetCodePageEncoding(codePage);
            }
            int count = cachedEncoding.GetChars(hexByte, decodedChars);
            if (count > 0) Emit(decodedChars[0]);
        }

        private void ReadWord()
        {
            ParseControlWord(out ReadOnlySpan<char> word, out int arg);
            ApplyControlWord(word, arg);
        }

        private void ParseControlWord(out ReadOnlySpan<char> word, out int arg)
        {
            int start = pos;
            while (pos + 1 < rtf.Length && char.IsAsciiLetter(rtf[pos + 1])) pos++;
            word = rtf.AsSpan(start, pos + 1 - start);
            int numStart = pos + 1;
            if (pos + 1 < rtf.Length && rtf[pos + 1] == '-') pos++;
            while (pos + 1 < rtf.Length && char.IsAsciiDigit(rtf[pos + 1])) pos++;
            int.TryParse(rtf.AsSpan(numStart, pos + 1 - numStart), out arg);
            if (pos + 1 < rtf.Length && rtf[pos + 1] == ' ') pos++;
        }

        private void ApplyControlWord(ReadOnlySpan<char> word, int arg)
        {
            if (HiddenLookup.Contains(word))
            {
                state = state with { Hidden = true };
                return;
            }
            switch (word)
            {
                case "fonttbl": state = state with { Hidden = true, FontTable = true }; break;
                case "f": state = state with { Font = arg }; break;
                case "fcharset" when state.FontTable && state.Font >= 0:
                    fontPages[state.Font] = CharsetToCodePage(arg, state.Page);
                    break;
                case "ansicpg": state = state with { Page = arg }; break;
                case "uc": state = state with { SkipCount = Math.Max(0, arg) }; break;
                case "u": if (!state.Hidden) text.Append((char)arg); skip = state.SkipCount; break;
                case "par": case "line": Emit('\n'); break;
                case "tab": Emit('\t'); break;
                case "endash": Emit('–'); break;
                case "emdash": Emit('—'); break;
                case "bullet": Emit('•'); break;
                case "lquote": Emit('‘'); break;
                case "rquote": Emit('’'); break;
                case "ldblquote": Emit('“'); break;
                case "rdblquote": Emit('”'); break;
                case "bin": pos += Math.Clamp(arg, 0, rtf.Length - pos - 1); break;
            }
        }

        private static Encoding GetCodePageEncoding(int codePage)
        {
            try { return Encoding.GetEncoding(codePage); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                return DefaultRtfEncoding;
            }
        }

        private static int CharsetToCodePage(int charset, int fallback) => charset switch
        {
            128 => 932,
            129 => 949,
            134 => 936,
            136 => 950,
            161 => 1253,
            162 => 1254,
            163 => 1258,
            177 => 1255,
            178 => 1256,
            186 => 1257,
            204 => 1251,
            222 => 874,
            238 => 1250,
            _ => fallback
        };
    }
}

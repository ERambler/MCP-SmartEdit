namespace SmartEdit.Mcp.Rpc;

/// <summary>
/// v0.13.7: tool results are JSON inside JSON, so the agent reads the inner text literally. The relaxed encoder
/// (RpcJson.Wire) leaves BMP characters as is but still spells every character outside the BMP (emoji, some symbols)
/// as a surrogate pair escape: 12 characters where 2 would do. This puts such pairs back as text.
/// The walk is string-aware: an escaped backslash never starts an escape, so literal "\uD83D" text is left alone.
/// </summary>
public static class JsonText {
    public static string WithEmoji(string json) {
        if (!json.Contains("\\u", StringComparison.Ordinal)) return json;
        var sb = new System.Text.StringBuilder(json.Length);
        for (int i = 0; i < json.Length; i++) {
            char c = json[i];
            if (c != '\\' || i + 1 >= json.Length) { sb.Append(c); continue; }
            char next = json[i + 1];
            if (next == '\\') { sb.Append("\\\\"); i++; continue; }
            if (next == 'u' && i + 11 < json.Length && json[i + 6] == '\\' && json[i + 7] == 'u') {
                int high = Hex(json, i + 2), low = Hex(json, i + 8);
                if (high is >= 0xD800 and <= 0xDBFF && low is >= 0xDC00 and <= 0xDFFF) {
                    sb.Append((char)high).Append((char)low);
                    i += 11;
                    continue;
                }
            }
            sb.Append(c); // any other escape: the backslash is copied, the next character follows on the next turn
        }
        return sb.ToString();
    }

    /// <summary>Four hex digits at <paramref name="at"/>, or -1.</summary>
    static int Hex(string s, int at) {
        int value = 0;
        for (int k = 0; k < 4; k++) {
            char d = s[at + k];
            int digit = d is >= '0' and <= '9' ? d - '0' : d is >= 'A' and <= 'F' ? d - 'A' + 10 : d is >= 'a' and <= 'f' ? d - 'a' + 10 : -1;
            if (digit < 0) return -1;
            value = value * 16 + digit;
        }
        return value;
    }
}

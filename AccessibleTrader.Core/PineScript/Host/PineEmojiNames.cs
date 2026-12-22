namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// CLDR short names for the emoji and symbols a Pine script is likely to print. The table is
/// deliberately bundled and small (about 200 common emoji and the common geometric symbols):
/// speech never reads a glyph as a glyph, and an unknown one falls back to "emoji" or "symbol".
/// </summary>
public static class PineEmojiNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        // Faces and people
        ["😀"] = "grinning face", ["😃"] = "grinning face with big eyes", ["😄"] = "grinning face with smiling eyes",
        ["😁"] = "beaming face with smiling eyes", ["😆"] = "grinning squinting face", ["😅"] = "grinning face with sweat",
        ["😂"] = "face with tears of joy", ["🤣"] = "rolling on the floor laughing", ["😊"] = "smiling face with smiling eyes",
        ["🙂"] = "slightly smiling face", ["😉"] = "winking face", ["😍"] = "smiling face with heart eyes",
        ["😘"] = "face blowing a kiss", ["😎"] = "smiling face with sunglasses", ["🤔"] = "thinking face",
        ["😐"] = "neutral face", ["😑"] = "expressionless face", ["😏"] = "smirking face",
        ["😒"] = "unamused face", ["😞"] = "disappointed face", ["😔"] = "pensive face",
        ["😟"] = "worried face", ["😢"] = "crying face", ["😭"] = "loudly crying face",
        ["😡"] = "pouting face", ["😱"] = "face screaming in fear", ["😴"] = "sleeping face",
        ["🤯"] = "exploding head", ["😬"] = "grimacing face", ["🤑"] = "money mouth face",
        ["🤓"] = "nerd face", ["🧐"] = "face with monocle", ["🥳"] = "partying face",
        ["😇"] = "smiling face with halo", ["🤠"] = "cowboy hat face", ["🫡"] = "saluting face",
        ["👀"] = "eyes", ["👁"] = "eye", ["🧠"] = "brain", ["💪"] = "flexed biceps",
        ["👍"] = "thumbs up", ["👎"] = "thumbs down", ["👏"] = "clapping hands", ["🙏"] = "folded hands",
        ["👋"] = "waving hand", ["🫵"] = "index pointing at the viewer", ["✋"] = "raised hand",
        // Nature and weather
        ["🔥"] = "fire", ["💧"] = "droplet", ["🌊"] = "water wave", ["⚡"] = "high voltage",
        ["❄"] = "snowflake", ["☀"] = "sun", ["🌙"] = "crescent moon", ["⭐"] = "star",
        ["🌟"] = "glowing star", ["✨"] = "sparkles", ["💫"] = "dizzy", ["☁"] = "cloud",
        ["🌧"] = "cloud with rain", ["⛈"] = "cloud with lightning and rain", ["🌈"] = "rainbow",
        ["🌪"] = "tornado", ["🌋"] = "volcano", ["🌱"] = "seedling", ["🌲"] = "evergreen tree",
        ["🍀"] = "four leaf clover", ["🌸"] = "cherry blossom", ["🌻"] = "sunflower", ["🌹"] = "rose",
        ["🐂"] = "ox", ["🐻"] = "bear", ["🦁"] = "lion", ["🐯"] = "tiger", ["🐺"] = "wolf",
        ["🦅"] = "eagle", ["🦈"] = "shark", ["🐢"] = "turtle", ["🐘"] = "elephant", ["🐳"] = "spouting whale",
        ["🦋"] = "butterfly", ["🐝"] = "honeybee", ["🐜"] = "ant", ["🦂"] = "scorpion", ["🐍"] = "snake",
        // Objects and money
        ["🚀"] = "rocket", ["🛰"] = "satellite", ["✈"] = "airplane", ["🚗"] = "automobile", ["🚂"] = "locomotive",
        ["⚓"] = "anchor", ["💰"] = "money bag", ["💵"] = "dollar banknote", ["💴"] = "yen banknote",
        ["💶"] = "euro banknote", ["💷"] = "pound banknote", ["💸"] = "money with wings", ["💎"] = "gem stone",
        ["🪙"] = "coin", ["🏦"] = "bank", ["🏛"] = "classical building", ["🏢"] = "office building",
        ["🏭"] = "factory", ["🏠"] = "house", ["🔑"] = "key", ["🔒"] = "locked", ["🔓"] = "unlocked",
        ["🔔"] = "bell", ["🔕"] = "bell with slash", ["📣"] = "megaphone", ["📢"] = "loudspeaker",
        ["📌"] = "pushpin", ["📎"] = "paperclip", ["🔗"] = "link", ["🧭"] = "compass",
        ["⚙"] = "gear", ["🔧"] = "wrench", ["🔨"] = "hammer", ["🛠"] = "hammer and wrench",
        ["🛡"] = "shield", ["⚔"] = "crossed swords", ["⚖"] = "balance scale", ["⏰"] = "alarm clock",
        ["⏳"] = "hourglass not done", ["⌛"] = "hourglass done", ["📅"] = "calendar", ["📆"] = "tear off calendar",
        ["📈"] = "chart increasing", ["📉"] = "chart decreasing", ["📊"] = "bar chart", ["📋"] = "clipboard",
        ["📄"] = "page facing up", ["📝"] = "memo", ["📰"] = "newspaper", ["📖"] = "open book",
        ["🔍"] = "magnifying glass tilted left", ["🔎"] = "magnifying glass tilted right", ["💡"] = "light bulb",
        ["🔬"] = "microscope", ["🔭"] = "telescope", ["🖥"] = "desktop computer", ["💻"] = "laptop",
        ["📱"] = "mobile phone", ["☎"] = "telephone", ["📡"] = "satellite antenna", ["🔋"] = "battery",
        ["🔌"] = "electric plug", ["🎯"] = "direct hit", ["🎲"] = "game die", ["🎰"] = "slot machine",
        ["🏆"] = "trophy", ["🥇"] = "1st place medal", ["🥈"] = "2nd place medal", ["🥉"] = "3rd place medal",
        ["🎁"] = "wrapped gift", ["🎉"] = "party popper", ["🎊"] = "confetti ball", ["🎈"] = "balloon",
        ["💣"] = "bomb", ["🧨"] = "firecracker", ["🩹"] = "adhesive bandage", ["💊"] = "pill",
        ["🧪"] = "test tube", ["🧬"] = "dna", ["🔮"] = "crystal ball", ["🪄"] = "magic wand",
        ["📏"] = "straight ruler", ["📐"] = "triangular ruler", ["✂"] = "scissors", ["🖊"] = "pen",
        ["✏"] = "pencil", ["🖌"] = "paintbrush", ["🖍"] = "crayon", ["📦"] = "package",
        ["🗂"] = "card index dividers", ["🗃"] = "card file box", ["🗄"] = "file cabinet", ["🗑"] = "wastebasket",
        ["♻"] = "recycling symbol", ["🚩"] = "triangular flag", ["🏁"] = "chequered flag", ["🏳"] = "white flag",
        ["🏴"] = "black flag", ["🚦"] = "vertical traffic light", ["🛑"] = "stop sign", ["🚧"] = "construction",
        // Status circles and marks
        ["🟢"] = "green circle", ["🔴"] = "red circle", ["🔵"] = "blue circle", ["🟡"] = "yellow circle",
        ["🟠"] = "orange circle", ["🟣"] = "purple circle", ["⚪"] = "white circle", ["⚫"] = "black circle",
        ["🟤"] = "brown circle", ["🟩"] = "green square", ["🟥"] = "red square", ["🟦"] = "blue square",
        ["🟨"] = "yellow square", ["🟧"] = "orange square", ["🟪"] = "purple square", ["⬛"] = "black large square",
        ["⬜"] = "white large square", ["🔺"] = "red triangle pointed up", ["🔻"] = "red triangle pointed down",
        ["🔶"] = "large orange diamond", ["🔷"] = "large blue diamond", ["🔸"] = "small orange diamond",
        ["🔹"] = "small blue diamond", ["❤"] = "red heart", ["🧡"] = "orange heart", ["💛"] = "yellow heart",
        ["💚"] = "green heart", ["💙"] = "blue heart", ["💜"] = "purple heart", ["🖤"] = "black heart",
        ["🤍"] = "white heart", ["💔"] = "broken heart", ["❣"] = "heart exclamation", ["💯"] = "hundred points",
        ["✅"] = "check mark button", ["☑"] = "check box with check", ["✔"] = "check mark",
        ["❌"] = "cross mark", ["❎"] = "cross mark button", ["✖"] = "multiplication sign", ["✗"] = "ballot x",
        ["❓"] = "red question mark", ["❔"] = "white question mark", ["❗"] = "exclamation mark", ["⚠"] = "warning", ["🚫"] = "prohibited", ["⛔"] = "no entry",
        ["ℹ"] = "information", ["🔞"] = "no one under eighteen", ["♾"] = "infinity",
        ["➕"] = "plus", ["➖"] = "minus", ["➗"] = "divide", ["✳"] = "eight spoked asterisk",
        ["🔄"] = "counterclockwise arrows button", ["🔃"] = "clockwise vertical arrows",
        // Geometric symbols and arrows
        ["▲"] = "up triangle", ["▼"] = "down triangle", ["▶"] = "right triangle", ["◀"] = "left triangle",
        ["◆"] = "diamond", ["◇"] = "white diamond", ["■"] = "black square", ["□"] = "white square",
        ["●"] = "circle", ["○"] = "white circle", ["★"] = "star", ["☆"] = "white star",
        ["✚"] = "heavy plus sign", ["✛"] = "open centre cross", ["✜"] = "heavy open centre cross",
        ["✓"] = "check mark", ["✘"] = "heavy ballot x", ["△"] = "white up triangle", ["▽"] = "white down triangle",
        ["▷"] = "white right triangle", ["◁"] = "white left triangle", ["▴"] = "small up triangle", ["▾"] = "small down triangle",
        ["➤"] = "right arrowhead", ["➜"] = "heavy round tipped right arrow", ["⮝"] = "up arrowhead", ["⮟"] = "down arrowhead",
        ["↑"] = "up arrow", ["↓"] = "down arrow", ["→"] = "right arrow", ["←"] = "left arrow",
        ["↔"] = "left right arrow", ["↕"] = "up down arrow", ["↗"] = "up right arrow", ["↘"] = "down right arrow",
        ["↖"] = "up left arrow", ["↙"] = "down left arrow", ["⇧"] = "upwards white arrow",
        ["⇩"] = "downwards white arrow", ["⤴"] = "arrow pointing rightwards then curving upwards",
        ["⤵"] = "arrow pointing rightwards then curving downwards", ["➡"] = "right arrow",
        ["⬅"] = "left arrow", ["⬆"] = "up arrow", ["⬇"] = "down arrow", ["↩"] = "right arrow curving left",
        ["↪"] = "left arrow curving right", ["🔁"] = "repeat button", ["🔂"] = "repeat single button",
        ["※"] = "reference mark", ["§"] = "section sign", ["¶"] = "pilcrow", ["†"] = "dagger",
        ["‡"] = "double dagger", ["•"] = "bullet", ["·"] = "middle dot", ["—"] = "em dash",
        ["∞"] = "infinity", ["≈"] = "almost equal to", ["≠"] = "not equal to", ["≤"] = "less than or equal to",
        ["≥"] = "greater than or equal to", ["±"] = "plus minus sign", ["×"] = "multiplication sign",
        ["÷"] = "division sign", ["√"] = "square root", ["∑"] = "n ary summation", ["∆"] = "increment",
        ["∇"] = "nabla", ["°"] = "degree sign", ["©"] = "copyright", ["®"] = "registered",
        ["™"] = "trade mark",
    };

    public static bool TryName(string text, out string name) => Names.TryGetValue(Normalise(text), out name!);

    public static bool LooksLikeEmojiOrSymbol(int codePoint)
    {
        if (codePoint < 0x80) return false;
        // 0x2190-0x2BFF covers arrows, technical, shapes, dingbats and the arrow supplement;
        // 0x1F000 and up covers every emoji block, regional indicators (flags) among them.
        return codePoint >= 0x1F000
            || codePoint is >= 0x2190 and <= 0x2BFF
            || codePoint is >= 0xFE00 and <= 0xFE0F;
    }

    /// <summary>A regional indicator letter (two of them make a flag), as its capital letter.</summary>
    public static char? RegionalLetter(int codePoint)
        => codePoint is >= 0x1F1E6 and <= 0x1F1FF ? (char)('A' + codePoint - 0x1F1E6) : null;

    public static string? NameOf(int codePoint)
    {
        string key = char.ConvertFromUtf32(codePoint);
        if (Names.TryGetValue(key, out var name)) return name;
        if (key == "\uFE0F" || key == "\u200D" || codePoint is >= 0x1F3FB and <= 0x1F3FF) return null;
        if (codePoint >= 0x1F000) return "emoji";
        if (LooksLikeEmojiOrSymbol(codePoint)) return "symbol";
        return null;
    }

    private static string Normalise(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
            if (c != '\uFE0F' && c != '\u200D') sb.Append(c);
        return sb.ToString();
    }
}

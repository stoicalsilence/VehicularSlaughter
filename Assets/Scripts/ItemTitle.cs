using TMPro;
using UnityEngine;

// TMP 3.0 lays out fallback combining marks as separate glyphs, including bold spacing.
internal static class ItemTitle
{
    internal static void Set(TMP_Text label, string name)
    {
        label.OnPreRenderText -= PlaceMarks;
        if (name != null && name.IndexOf('\u0338') >= 0)
            label.OnPreRenderText += PlaceMarks;
        label.text = name;
    }

    private static void PlaceMarks(TMP_TextInfo info)
    {
        TMP_CharacterInfo letter = default;
        for (int i = 0; i < info.characterCount; i++)
        {
            var glyph = info.characterInfo[i];
            if (glyph.character < '\u0300' || glyph.character > '\u036f')
            {
                letter = glyph;
                continue;
            }
            if (!letter.isVisible || !glyph.isVisible || glyph.lineNumber != letter.lineNumber) continue;
            Vector3 centre = (letter.bottomLeft + letter.topRight) * .5f;
            float em = letter.pointSize;
            float scale = .65f;
            switch (glyph.character)
            {
                case '\u0338': case '\u0337': case '\u0334':
                    scale = .9f;
                    break;
                case '\u0332': case '\u0321': case '\u035a':
                    centre.y = letter.baseLine - (letter.character == 'g' ? .26f : .10f) * em;
                    break;
                default:
                    centre.y = letter.baseLine + (letter.character == 'T' ? .73f : .59f) * em;
                    break;
            }
            var vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
            Vector3 origin = (glyph.bottomLeft + glyph.topRight) * .5f;
            for (int j = glyph.vertexIndex; j < glyph.vertexIndex + 4; j++)
                vertices[j] = centre + (vertices[j] - origin) * scale;
        }
    }
}

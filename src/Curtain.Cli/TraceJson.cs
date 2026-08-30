using System.Globalization;
using System.Text;
using Curtain.Backend;

namespace Curtain.Cli;

// Turns a finished run into the JSON the HTML player reads.
// Written by hand because the shape is tiny and the numbers need rounding.
public static class TraceJson
{
    public static string Build(string patternName, string sourceCode, World world, RunResult result)
    {
        StringBuilder json = new StringBuilder();

        json.Append("{\"pattern\":").Append(Text(patternName));
        json.Append(",\"source\":").Append(Text(sourceCode));
        json.Append(",\"duration\":").Append(Number(result.ElapsedSeconds));
        json.Append(",\"fired\":").Append(result.Spawns.Count);
        json.Append(",\"peak\":").Append(result.PeakBullets);

        json.Append(",\"world\":{");
        json.Append("\"w\":").Append(Number(world.Width));
        json.Append(",\"h\":").Append(Number(world.Height));
        json.Append(",\"sx\":").Append(Number(world.SourceX));
        json.Append(",\"sy\":").Append(Number(world.SourceY));
        json.Append(",\"px\":").Append(Number(world.PlayerX));
        json.Append(",\"py\":").Append(Number(world.PlayerY));
        json.Append('}');

        json.Append(",\"bullets\":[");

        for (int i = 0; i < result.Tracks.Count; i++)
        {
            if (i > 0)
            {
                json.Append(',');
            }

            BulletTrack track = result.Tracks[i];

            json.Append("{\"c\":").Append(Text(track.Color));
            json.Append(",\"r\":").Append(Number(track.Radius));
            json.Append(",\"d\":").Append(Number(track.DeathTime));
            json.Append(",\"s\":[");

            for (int j = 0; j < track.Segments.Count; j++)
            {
                if (j > 0)
                {
                    json.Append(',');
                }

                Segment segment = track.Segments[j];

                json.Append('[').Append(Number(segment.Time));
                json.Append(',').Append(Number(segment.X));
                json.Append(',').Append(Number(segment.Y));
                json.Append(',').Append(Number(segment.Angle));
                json.Append(',').Append(Number(segment.Speed));
                json.Append(']');
            }

            json.Append("]}");
        }

        json.Append("]}");

        return json.ToString();
    }

    // Round off the float noise, and use InvariantCulture so a comma locale can't break the JSON.
    private static string Number(double value)
    {
        return Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string Text(string value)
    {
        StringBuilder escaped = new StringBuilder("\"");

        foreach (char c in value)
        {
            switch (c)
            {
                case '"': escaped.Append("\\\""); break;
                case '\\': escaped.Append("\\\\"); break;
                case '\n': escaped.Append("\\n"); break;
                case '\r': escaped.Append("\\r"); break;
                case '\t': escaped.Append("\\t"); break;
                default:
                    // Escape control chars, plus '<' so a "</script>" in the source can't close the tag.
                    if (c < ' ' || c == '<')
                    {
                        escaped.Append("\\u").Append(((int)c).ToString("x4"));
                    }
                    else
                    {
                        escaped.Append(c);
                    }
                    break;
            }
        }

        return escaped.Append('"').ToString();
    }
}

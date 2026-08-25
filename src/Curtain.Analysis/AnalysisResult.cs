namespace Curtain.Analysis;

// What the analyser hands to the backend.
// The interpreter looks patterns and bullets up by name at runtime, and the
// analyser already built those tables, so it passes them along.
public class AnalysisResult
{
    public Dictionary<string, PatternSymbol> Patterns;
    public Dictionary<string, BulletSymbol> Bullets;

    public AnalysisResult(
        Dictionary<string, PatternSymbol> patterns,
        Dictionary<string, BulletSymbol> bullets)
    {
        Patterns = patterns;
        Bullets = bullets;
    }
}

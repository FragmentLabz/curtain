namespace Curtain.Core.Syntax;

public enum TokenKind
{
    // ── literals ────────────────────────────────────────────────────────────
    Number,      // 120, 0.05
    Angle,       // 13deg, 1.57rad      -> stored in degrees
    Duration,    // 0.05s, 250ms        -> stored in seconds
    Color,       // #ff4488
    String,      // "text"
    Identifier,  // a, angle_to, Homing

    // ── keywords ────────────────────────────────────────────────────────────
    Pattern, Bullet, Var, Repeat, Wait, Fire, Spread, Over, From,
    Parallel, On, Spawn, Despawn, Turn, Toward, If, Else,
    It, Player, True, False,

    // ── operators ───────────────────────────────────────────────────────────
    Plus, Minus, Star, Slash, Percent,
    Equals, PlusEquals, MinusEquals, StarEquals, SlashEquals,
    EqualsEquals, BangEquals, Less, LessEquals, Greater, GreaterEquals,
    AmpAmp, PipePipe, Bang,

    // ── punctuation ─────────────────────────────────────────────────────────
    LParen, RParen, LBrace, RBrace, LBracket, RBracket,
    Comma, Colon, Dot, Semicolon,

    // ── control ─────────────────────────────────────────────────────────────
    EndOfFile,
    Unknown
}

public static class TokenKindExtensions
{
    /// <summary>
    /// How to name this token kind inside an error message. Parser errors read
    /// far better as "expected '}'" than "expected RBrace".
    /// </summary>
    public static string Display(this TokenKind kind) => kind switch
    {
        TokenKind.Number => "a number",
        TokenKind.Angle => "an angle",
        TokenKind.Duration => "a duration",
        TokenKind.Color => "a colour",
        TokenKind.String => "a string",
        TokenKind.Identifier => "a name",
        TokenKind.EndOfFile => "end of file",

        TokenKind.Pattern => "'pattern'",
        TokenKind.Bullet => "'bullet'",
        TokenKind.Var => "'var'",
        TokenKind.Repeat => "'repeat'",
        TokenKind.Wait => "'wait'",
        TokenKind.Fire => "'fire'",
        TokenKind.Spread => "'spread'",
        TokenKind.Over => "'over'",
        TokenKind.From => "'from'",
        TokenKind.Parallel => "'parallel'",
        TokenKind.On => "'on'",
        TokenKind.Spawn => "'spawn'",
        TokenKind.Despawn => "'despawn'",
        TokenKind.Turn => "'turn'",
        TokenKind.Toward => "'toward'",
        TokenKind.If => "'if'",
        TokenKind.Else => "'else'",
        TokenKind.It => "'it'",
        TokenKind.Player => "'player'",
        TokenKind.True => "'true'",
        TokenKind.False => "'false'",

        TokenKind.Plus => "'+'",
        TokenKind.Minus => "'-'",
        TokenKind.Star => "'*'",
        TokenKind.Slash => "'/'",
        TokenKind.Percent => "'%'",
        TokenKind.Equals => "'='",
        TokenKind.PlusEquals => "'+='",
        TokenKind.MinusEquals => "'-='",
        TokenKind.StarEquals => "'*='",
        TokenKind.SlashEquals => "'/='",
        TokenKind.EqualsEquals => "'=='",
        TokenKind.BangEquals => "'!='",
        TokenKind.Less => "'<'",
        TokenKind.LessEquals => "'<='",
        TokenKind.Greater => "'>'",
        TokenKind.GreaterEquals => "'>='",
        TokenKind.AmpAmp => "'&&'",
        TokenKind.PipePipe => "'||'",
        TokenKind.Bang => "'!'",

        TokenKind.LParen => "'('",
        TokenKind.RParen => "')'",
        TokenKind.LBrace => "'{'",
        TokenKind.RBrace => "'}'",
        TokenKind.LBracket => "'['",
        TokenKind.RBracket => "']'",
        TokenKind.Comma => "','",
        TokenKind.Colon => "':'",
        TokenKind.Dot => "'.'",
        TokenKind.Semicolon => "';'",

        _ => kind.ToString().ToLowerInvariant()
    };
}

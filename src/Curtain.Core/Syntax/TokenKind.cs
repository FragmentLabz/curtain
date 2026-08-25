namespace Curtain.Core.Syntax;

public enum TokenKind
{
    // literals
    Number,      // 120, 0.05
    Angle,       // 13deg, 1.57rad      -> stored in degrees
    Duration,    // 0.05s, 250ms        -> stored in seconds
    Color,       // #ff4488
    String,      // "text"
    Identifier,  // a, angle_to, Homing

    // keywords
    Pattern, Bullet, Var, Repeat, Wait, Fire, Spread, Over, From,
    Parallel, On, Spawn, Despawn, Turn, Toward, If, Else,
    It, Player, True, False,

    // operators
    Plus, Minus, Star, Slash, Percent,
    Equals, PlusEquals, MinusEquals, StarEquals, SlashEquals,
    EqualsEquals, BangEquals, Less, LessEquals, Greater, GreaterEquals,
    AmpAmp, PipePipe, Bang,

    // punctuation
    LParen, RParen, LBrace, RBrace, LBracket, RBracket,
    Comma, Colon, Dot, Semicolon,

    // control
    EndOfFile,
    Unknown
}

public static class TokenKindExtensions
{
    // How to name this token kind in an error message: "expected '}'" reads
    // better than "expected RBrace".
    public static string Display(this TokenKind kind)
    {
        switch (kind)
        {
            case TokenKind.Number: return "a number";
            case TokenKind.Angle: return "an angle";
            case TokenKind.Duration: return "a duration";
            case TokenKind.Color: return "a colour";
            case TokenKind.String: return "a string";
            case TokenKind.Identifier: return "a name";
            case TokenKind.EndOfFile: return "end of file";

            case TokenKind.Pattern: return "'pattern'";
            case TokenKind.Bullet: return "'bullet'";
            case TokenKind.Var: return "'var'";
            case TokenKind.Repeat: return "'repeat'";
            case TokenKind.Wait: return "'wait'";
            case TokenKind.Fire: return "'fire'";
            case TokenKind.Spread: return "'spread'";
            case TokenKind.Over: return "'over'";
            case TokenKind.From: return "'from'";
            case TokenKind.Parallel: return "'parallel'";
            case TokenKind.On: return "'on'";
            case TokenKind.Spawn: return "'spawn'";
            case TokenKind.Despawn: return "'despawn'";
            case TokenKind.Turn: return "'turn'";
            case TokenKind.Toward: return "'toward'";
            case TokenKind.If: return "'if'";
            case TokenKind.Else: return "'else'";
            case TokenKind.It: return "'it'";
            case TokenKind.Player: return "'player'";
            case TokenKind.True: return "'true'";
            case TokenKind.False: return "'false'";

            case TokenKind.Plus: return "'+'";
            case TokenKind.Minus: return "'-'";
            case TokenKind.Star: return "'*'";
            case TokenKind.Slash: return "'/'";
            case TokenKind.Percent: return "'%'";
            case TokenKind.Equals: return "'='";
            case TokenKind.PlusEquals: return "'+='";
            case TokenKind.MinusEquals: return "'-='";
            case TokenKind.StarEquals: return "'*='";
            case TokenKind.SlashEquals: return "'/='";
            case TokenKind.EqualsEquals: return "'=='";
            case TokenKind.BangEquals: return "'!='";
            case TokenKind.Less: return "'<'";
            case TokenKind.LessEquals: return "'<='";
            case TokenKind.Greater: return "'>'";
            case TokenKind.GreaterEquals: return "'>='";
            case TokenKind.AmpAmp: return "'&&'";
            case TokenKind.PipePipe: return "'||'";
            case TokenKind.Bang: return "'!'";

            case TokenKind.LParen: return "'('";
            case TokenKind.RParen: return "')'";
            case TokenKind.LBrace: return "'{'";
            case TokenKind.RBrace: return "'}'";
            case TokenKind.LBracket: return "'['";
            case TokenKind.RBracket: return "']'";
            case TokenKind.Comma: return "','";
            case TokenKind.Colon: return "':'";
            case TokenKind.Dot: return "'.'";
            case TokenKind.Semicolon: return "';'";

            default: return kind.ToString().ToLowerInvariant();
        }
    }
}

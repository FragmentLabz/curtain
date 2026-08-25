using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Analysis;

// The three things a Curtain program can declare a name for.

public class VariableSymbol
{
    public string Name;
    public CurtainType Type;
    public TextSpan DeclaredAt;

    public VariableSymbol(string name, CurtainType type, TextSpan declaredAt)
    {
        Name = name;
        Type = type;
        DeclaredAt = declaredAt;
    }
}

public class PatternSymbol
{
    public string Name;
    public PatternDecl Declaration;
    public TextSpan DeclaredAt;

    public PatternSymbol(string name, PatternDecl declaration, TextSpan declaredAt)
    {
        Name = name;
        Declaration = declaration;
        DeclaredAt = declaredAt;
    }
}

public class BulletSymbol
{
    public string Name;
    public BulletDecl Declaration;
    public TextSpan DeclaredAt;

    public BulletSymbol(string name, BulletDecl declaration, TextSpan declaredAt)
    {
        Name = name;
        Declaration = declaration;
        DeclaredAt = declaredAt;
    }
}

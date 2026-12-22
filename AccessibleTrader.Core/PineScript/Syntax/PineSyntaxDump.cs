using System.Text;

namespace AccessibleTrader.Core.PineScript.Syntax;

public static class PineSyntaxDump
{
    public static string Statements(PineSyntaxTree tree) =>
        string.Join("\n", tree.Statements.Select(DumpStatement));

    private static string DumpStatement(PineStatement statement) => statement switch
    {
        PineVariableDeclaration d => DumpDecl(d),
        PineTupleDeclaration t => $"(tdecl ({string.Join(" ", t.Names)}) {DumpExpr(t.Value)})",
        PineReassignment r => $"(:= {DumpExpr(r.Target)} {DumpExpr(r.Value)})",
        PineCompoundAssignment c => $"({c.Operator} {DumpExpr(c.Target)} {DumpExpr(c.Value)})",
        PineExpressionStatement e => DumpExpr(e.Expression),
        PineBlockStatement b => DumpBlock(b),
        PineFunctionDeclaration f => DumpFunction(f),
        PineTypeDeclaration t => DumpTypeDeclaration(t),
        PineEnumDeclaration e => DumpEnum(e),
        PineImportStatement i => DumpImport(i),
        PineBreakStatement => "(break)",
        PineContinueStatement => "(continue)",
        _ => throw new InvalidOperationException("unknown statement"),
    };

    private static string DumpDecl(PineVariableDeclaration d)
    {
        var sb = new StringBuilder("(decl");
        if (d.Mode != PineDeclarationMode.None)
            sb.Append(d.Mode == PineDeclarationMode.Var ? " var" : " varip");
        if (d.Type is not null) sb.Append(' ').Append(DumpType(d.Type));
        sb.Append(' ').Append(d.Name).Append(' ').Append(DumpExpr(d.Value)).Append(')');
        return sb.ToString();
    }

    private static string DumpBlock(PineBlockStatement block)
    {
        if (block.Statements.Count == 0) return "(block)";
        return "(block " + string.Join(" ", block.Statements.Select(DumpStatement)) + ")";
    }

    private static string DumpFunction(PineFunctionDeclaration f)
    {
        var sb = new StringBuilder("(func");
        if (f.Export) sb.Append(" export");
        if (f.Method) sb.Append(" method");
        sb.Append(' ').Append(f.Name);
        foreach (var p in f.Parameters)
        {
            sb.Append(" (param");
            if (p.Type is not null) sb.Append(' ').Append(DumpType(p.Type));
            sb.Append(' ').Append(p.Name);
            if (p.Default is not null) sb.Append(' ').Append(DumpExpr(p.Default));
            sb.Append(')');
        }
        sb.Append(' ').Append(DumpStatement(f.Body)).Append(')');
        return sb.ToString();
    }

    private static string DumpTypeDeclaration(PineTypeDeclaration t)
    {
        var sb = new StringBuilder("(type ").Append(t.Name);
        foreach (var f in t.Fields)
        {
            sb.Append(" (field");
            if (f.Varip) sb.Append(" varip");
            sb.Append(' ').Append(DumpType(f.Type)).Append(' ').Append(f.Name);
            if (f.Default is not null) sb.Append(' ').Append(DumpExpr(f.Default));
            sb.Append(')');
        }
        sb.Append(')');
        return sb.ToString();
    }

    private static string DumpEnum(PineEnumDeclaration e)
    {
        var sb = new StringBuilder("(enum ").Append(e.Name);
        foreach (var m in e.Members)
        {
            sb.Append(" (item ").Append(m.Name);
            if (m.Value is not null) sb.Append(' ').Append(DumpExpr(m.Value));
            sb.Append(')');
        }
        sb.Append(')');
        return sb.ToString();
    }

    private static string DumpImport(PineImportStatement i)
    {
        var sb = new StringBuilder("(import ")
            .Append(i.User).Append(' ').Append(i.Library).Append(' ').Append(i.Version);
        if (i.Alias is not null) sb.Append(' ').Append(i.Alias);
        sb.Append(')');
        return sb.ToString();
    }

    private static string DumpExpr(PineExpression expression) => expression switch
    {
        PineNameExpression n => n.Name,
        PineLiteralExpression l => l.RawText,
        PineMemberExpression m => $"(member {DumpExpr(m.Target)} {m.Name})",
        PineCallExpression c => DumpCall(c),
        PineHistoryExpression h => $"(hist {DumpExpr(h.Target)} {DumpExpr(h.Index)})",
        PineUnaryExpression u => $"({UnaryName(u.Operator)} {DumpExpr(u.Operand)})",
        PineBinaryExpression b => $"({b.Operator} {DumpExpr(b.Left)} {DumpExpr(b.Right)})",
        PineTernaryExpression t => $"(?: {DumpExpr(t.Condition)} {DumpExpr(t.WhenTrue)} {DumpExpr(t.WhenFalse)})",
        PineTupleExpression t => "(tuple" + (t.Items.Count == 0 ? "" : " " + string.Join(" ", t.Items.Select(DumpExpr))) + ")",
        PineIfExpression i => DumpIf(i),
        PineSwitchExpression s => DumpSwitch(s),
        PineForToExpression f => DumpForTo(f),
        PineForInExpression f => DumpForIn(f),
        PineWhileExpression w => $"(while {DumpExpr(w.Condition)} {DumpStatement(w.Body)})",
        _ => throw new InvalidOperationException("unknown expression"),
    };

    private static string DumpCall(PineCallExpression c)
    {
        var sb = new StringBuilder("(call ").Append(DumpExpr(c.Callee));
        if (c.TypeArguments.Count > 0)
        {
            sb.Append(" (targs");
            foreach (var t in c.TypeArguments) sb.Append(' ').Append(DumpType(t));
            sb.Append(')');
        }
        foreach (var a in c.Arguments)
        {
            sb.Append(' ');
            if (a.Name is null) sb.Append(DumpExpr(a.Value));
            else sb.Append("(arg ").Append(a.Name).Append(' ').Append(DumpExpr(a.Value)).Append(')');
        }
        sb.Append(')');
        return sb.ToString();
    }

    private static string UnaryName(string op) => op switch
    {
        "-" => "neg",
        "+" => "pos",
        "not" => "not",
        _ => op,
    };

    private static string DumpIf(PineIfExpression i)
    {
        var sb = new StringBuilder("(if ")
            .Append(DumpExpr(i.Condition)).Append(' ').Append(DumpStatement(i.Then));
        foreach (var elif in i.ElseIfs)
        {
            sb.Append(" (elif ").Append(DumpExpr(elif.Condition)).Append(' ')
                .Append(DumpStatement(elif.Body)).Append(')');
        }
        if (i.Else is not null)
            sb.Append(" (else ").Append(DumpStatement(i.Else)).Append(')');
        sb.Append(')');
        return sb.ToString();
    }

    private static string DumpSwitch(PineSwitchExpression s)
    {
        var sb = new StringBuilder("(switch");
        if (s.Subject is not null) sb.Append(' ').Append(DumpExpr(s.Subject));
        foreach (var c in s.Cases)
        {
            sb.Append(" (case ").Append(DumpExpr(c.Pattern!)).Append(' ')
                .Append(DumpStatement(c.Body)).Append(')');
        }
        if (s.Default is not null)
            sb.Append(" (default ").Append(DumpStatement(s.Default.Body)).Append(')');
        sb.Append(')');
        return sb.ToString();
    }

    private static string DumpForTo(PineForToExpression f)
    {
        var sb = new StringBuilder("(for ")
            .Append(f.Iterator).Append(' ')
            .Append(DumpExpr(f.From)).Append(' ')
            .Append(DumpExpr(f.To));
        if (f.By is not null) sb.Append(" (by ").Append(DumpExpr(f.By)).Append(')');
        sb.Append(' ').Append(DumpStatement(f.Body)).Append(')');
        return sb.ToString();
    }

    private static string DumpForIn(PineForInExpression f)
    {
        string vars = f.Variables.Count == 1
            ? f.Variables[0]
            : "(" + string.Join(" ", f.Variables) + ")";
        return $"(forin {vars} {DumpExpr(f.Collection)} {DumpStatement(f.Body)})";
    }

    private static string DumpType(PineTypeRef type) => "{" + DumpTypeBody(type) + "}";

    private static string DumpTypeBody(PineTypeRef type)
    {
        var sb = new StringBuilder();
        if (type.Qualifier is not null) sb.Append(type.Qualifier).Append(' ');
        sb.Append(type.Name);
        if (type.TypeArguments.Count > 0)
        {
            sb.Append('<').Append(string.Join(", ", type.TypeArguments.Select(DumpTypeBody))).Append('>');
        }
        if (type.ArraySuffix) sb.Append("[]");
        return sb.ToString();
    }
}

using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Tests;

internal static class PineSyntaxWalker
{
    public static IEnumerable<PineNode> AllNodes(PineSyntaxTree tree)
    {
        foreach (var s in tree.Statements)
            foreach (var n in Walk(s)) yield return n;
    }

    public static IEnumerable<PineStatement> AllStatements(PineSyntaxTree tree) =>
        AllNodes(tree).OfType<PineStatement>();

    private static IEnumerable<PineNode> Walk(PineNode? node)
    {
        if (node is null) yield break;
        yield return node;
        switch (node)
        {
            case PineVariableDeclaration d:
                foreach (var n in Walk(d.Type)) yield return n;
                foreach (var n in Walk(d.Value)) yield return n;
                break;
            case PineTupleDeclaration t:
                foreach (var n in Walk(t.Value)) yield return n;
                break;
            case PineReassignment r:
                foreach (var n in Walk(r.Target)) yield return n;
                foreach (var n in Walk(r.Value)) yield return n;
                break;
            case PineCompoundAssignment c:
                foreach (var n in Walk(c.Target)) yield return n;
                foreach (var n in Walk(c.Value)) yield return n;
                break;
            case PineExpressionStatement e:
                foreach (var n in Walk(e.Expression)) yield return n;
                break;
            case PineBlockStatement b:
                foreach (var s in b.Statements)
                    foreach (var n in Walk(s)) yield return n;
                break;
            case PineFunctionDeclaration f:
                foreach (var p in f.Parameters)
                    foreach (var n in Walk(p)) yield return n;
                foreach (var n in Walk(f.Body)) yield return n;
                break;
            case PineParameter p:
                foreach (var n in Walk(p.Type)) yield return n;
                foreach (var n in Walk(p.Default)) yield return n;
                break;
            case PineTypeDeclaration t:
                foreach (var field in t.Fields)
                    foreach (var n in Walk(field)) yield return n;
                break;
            case PineField f:
                foreach (var n in Walk(f.Type)) yield return n;
                foreach (var n in Walk(f.Default)) yield return n;
                break;
            case PineEnumDeclaration e:
                foreach (var m in e.Members)
                    foreach (var n in Walk(m)) yield return n;
                break;
            case PineEnumMember m:
                foreach (var n in Walk(m.Value)) yield return n;
                break;
            case PineTypeRef tr:
                foreach (var a in tr.TypeArguments)
                    foreach (var n in Walk(a)) yield return n;
                break;
            case PineMemberExpression m:
                foreach (var n in Walk(m.Target)) yield return n;
                break;
            case PineCallExpression c:
                foreach (var n in Walk(c.Callee)) yield return n;
                foreach (var ta in c.TypeArguments)
                    foreach (var n in Walk(ta)) yield return n;
                foreach (var a in c.Arguments)
                    foreach (var n in Walk(a)) yield return n;
                break;
            case PineCallArgument a:
                foreach (var n in Walk(a.Value)) yield return n;
                break;
            case PineHistoryExpression h:
                foreach (var n in Walk(h.Target)) yield return n;
                foreach (var n in Walk(h.Index)) yield return n;
                break;
            case PineUnaryExpression u:
                foreach (var n in Walk(u.Operand)) yield return n;
                break;
            case PineBinaryExpression b:
                foreach (var n in Walk(b.Left)) yield return n;
                foreach (var n in Walk(b.Right)) yield return n;
                break;
            case PineTernaryExpression t:
                foreach (var n in Walk(t.Condition)) yield return n;
                foreach (var n in Walk(t.WhenTrue)) yield return n;
                foreach (var n in Walk(t.WhenFalse)) yield return n;
                break;
            case PineTupleExpression t:
                foreach (var item in t.Items)
                    foreach (var n in Walk(item)) yield return n;
                break;
            case PineIfExpression i:
                foreach (var n in Walk(i.Condition)) yield return n;
                foreach (var n in Walk(i.Then)) yield return n;
                foreach (var elif in i.ElseIfs)
                    foreach (var n in Walk(elif)) yield return n;
                foreach (var n in Walk(i.Else)) yield return n;
                break;
            case PineElseIfClause e:
                foreach (var n in Walk(e.Condition)) yield return n;
                foreach (var n in Walk(e.Body)) yield return n;
                break;
            case PineSwitchExpression s:
                foreach (var n in Walk(s.Subject)) yield return n;
                foreach (var c in s.Cases)
                    foreach (var n in Walk(c)) yield return n;
                foreach (var n in Walk(s.Default)) yield return n;
                break;
            case PineSwitchCase c:
                foreach (var n in Walk(c.Pattern)) yield return n;
                foreach (var n in Walk(c.Body)) yield return n;
                break;
            case PineForToExpression f:
                foreach (var n in Walk(f.From)) yield return n;
                foreach (var n in Walk(f.To)) yield return n;
                foreach (var n in Walk(f.By)) yield return n;
                foreach (var n in Walk(f.Body)) yield return n;
                break;
            case PineForInExpression f:
                foreach (var n in Walk(f.Collection)) yield return n;
                foreach (var n in Walk(f.Body)) yield return n;
                break;
            case PineWhileExpression w:
                foreach (var n in Walk(w.Condition)) yield return n;
                foreach (var n in Walk(w.Body)) yield return n;
                break;
        }
    }
}

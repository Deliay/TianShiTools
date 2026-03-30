using System.Text.RegularExpressions;

namespace TianShiTools.Web.Components.Endfield;

public static partial class EnjoyExpression
{
    [GeneratedRegex(@"([A-Za-z][A-Za-z0-9_]+)|([+\-*/])|(\()|(\))|([0-9][0-9]*[.]?[0-9]*e?[0-9]*)")]
    private static partial Regex EnjoyVariableNameRegex();
    private static readonly Regex VariableNameRegex = EnjoyVariableNameRegex();

    private enum TokenType
    {
        Variable,
        Operator,
        LeftParent,
        RightParent,
        LiteralNumber,
        Unknown,
    }
    
    private readonly record struct LexicalToken(TokenType Type, string Content);

    private static IEnumerable<LexicalToken> Analyze(string expression)
    {
        var lastIndex = 0;
        foreach (Match match in VariableNameRegex.Matches(expression))
        {
            var pre = expression[lastIndex..match.Index].Trim();
            if (pre is {Length: > 0 }) yield return new LexicalToken(TokenType.Unknown, pre);
            if (match.Groups[1].Success) yield return new LexicalToken(TokenType.Variable, match.Groups[1].Value);
            else if (match.Groups[2].Success) yield return new LexicalToken(TokenType.Operator, match.Groups[2].Value);
            else if (match.Groups[3].Success) yield return new LexicalToken(TokenType.LeftParent, match.Groups[3].Value);
            else if (match.Groups[4].Success) yield return new LexicalToken(TokenType.RightParent, match.Groups[4].Value);
            else if (match.Groups[5].Success) yield return new LexicalToken(TokenType.LiteralNumber, match.Groups[5].Value);
            else yield return new LexicalToken(TokenType.Unknown, match.Value);
            lastIndex = match.Index + match.Length;
        }

        var suffix = expression[lastIndex..].Trim();
        if (suffix is { Length: > 0 }) yield return new LexicalToken(TokenType.Unknown, suffix);
    }

    private record EnjoyNode(LexicalToken Token);

    private record EnjoyVariable(LexicalToken Token) : EnjoyNode(Token);

    private record EnjoyLiteralNumber(LexicalToken Token) : EnjoyNode(Token);
    
    private record EnjoyExpr(
        EnjoyNode Left, EnjoyNode Right, LexicalToken Token)
        : EnjoyNode(Token);
    
    private static EnjoyNode ParseEnjoyExpr(IEnumerator<LexicalToken> tokens, Stack<EnjoyNode> stack)
    {
        while (tokens.MoveNext())
        {
            var token = tokens.Current;
            switch (token.Type)
            {
                case TokenType.Variable:
                    stack.Push(new EnjoyVariable(token));
                    break;
                case TokenType.LiteralNumber:
                    stack.Push(new EnjoyLiteralNumber(token));
                    break;
                case TokenType.Operator when stack.Peek() is not EnjoyVariable and not EnjoyExpr and not EnjoyLiteralNumber:
                    throw new InvalidOperationException("Bad expression!");
                case TokenType.Operator:
                {
                    var next = ParseEnjoyExpr(tokens, []);
                    return new EnjoyExpr(stack.Pop(), next, token);
                }
                default:
                    throw new NotImplementedException("Unsupported!");
            }
        }

        return stack.Count == 1 
            ? stack.Pop() 
            : throw new InvalidOperationException("Bad expression!");
    }

    private static Func<Dictionary<string, double>, double> CompileExpr(EnjoyExpr expr)
    {
        if (expr.Token.Type != TokenType.Operator) throw new InvalidOperationException("Invalid Operator!");
        var left = CompileEnjoyNode(expr.Left);
        var right = CompileEnjoyNode(expr.Right);

        return (dict) =>
        {
            var leftValue = left(dict);
            var rightValue = right(dict);
            return expr.Token.Content switch
            {
                "*" => leftValue * rightValue,
                "/" => leftValue / rightValue,
                "+" => leftValue + rightValue,
                "-" => leftValue - rightValue,
                _ => throw new InvalidOperationException("Unsupported operator!")
            };
        };
    }
    private static Func<Dictionary<string, double>, double> CompileEnjoyNode(EnjoyNode node)
    {
        return node switch
        {
            EnjoyVariable => (dict) => dict[node.Token.Content],
            EnjoyExpr expr => CompileExpr(expr),
            EnjoyLiteralNumber expr => _ => double.Parse(expr.Token.Content),
            _ => throw new NotImplementedException("Unsupported!")
        };
    }

    private static readonly Dictionary<string, Func<Dictionary<string, double>, double>> ExprCache = [];
    
    private static Func<Dictionary<string, double>, double> CompileEnjoyExpr(string expression)
    {
        if (ExprCache.TryGetValue(expression, out var func)) return func;
        using var tokens = Analyze(expression).GetEnumerator();
        var node = ParseEnjoyExpr(tokens, []);
        func = node switch
        {
            EnjoyVariable => (dict) => dict[node.Token.Content],
            EnjoyExpr expr => CompileExpr(expr),
            _ => throw new NotImplementedException("Unsupported!")
        };
        ExprCache.Add(expression, func);
        return func;
    }
    
    public static double Eval(string expression, Dictionary<string, double> variables)
    {
        return CompileEnjoyExpr(expression)(variables);
    }
}
// ───────────────────────────────────────────────────────────────
//  BeepQL Parser — recursive descent parser producing AST nodes
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.QuerySyntax;

public sealed class BeepQLParser
{
    private readonly List<Token> _tokens;
    private int _pos;

    public BeepQLParser(List<Token> tokens)
    {
        _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        _pos    = 0;
    }

    public static BeepQLStatement Parse(string ql)
    {
        var lexer  = new BeepQLLexer(ql);
        var tokens = lexer.Tokenize();
        var parser = new BeepQLParser(tokens);
        return parser.ParseStatement();
    }

    // ─── Top-level dispatch ─────────────────────────────────────────────

    public BeepQLStatement ParseStatement()
    {
        var kind = Current.Kind;

        if (kind == TokenKind.Select)
            return ParseSelect();

        if (kind == TokenKind.Create)
            return ParseCreate();

        if (kind == TokenKind.Drop)
            return ParseDrop();

        if (kind == TokenKind.Explain)
        {
            Advance(); // EXPLAIN
            var sel = ParseSelect();
            return new ExplainStatement { Query = sel };
        }

        throw Error($"Unexpected token '{Current.Value}'. Expected SELECT, CREATE, DROP, or EXPLAIN.");
    }

    // ─── SELECT ─────────────────────────────────────────────────────────

    private SelectStatement ParseSelect()
    {
        Expect(TokenKind.Select);
        var stmt = new SelectStatement();

        // columns
        stmt.Columns = ParseSelectColumns();

        // FROM
        Expect(TokenKind.From);
        stmt.From = ParseFromClause();

        // optional JOIN
        if (Current.Kind == TokenKind.Join || Current.Kind == TokenKind.Left || Current.Kind == TokenKind.Inner)
            stmt.Join = ParseJoinClause();

        // optional WHERE
        if (Current.Kind == TokenKind.Where)
        {
            Advance();
            stmt.Where = ParseExpression();
        }

        // optional GROUP BY
        if (Current.Kind == TokenKind.GroupBy)
        {
            Advance();
            ExpectIdentifier("BY"); // consume BY
            stmt.GroupBy = ParseExpressionList();
        }

        // optional WINDOW
        if (Current.Kind == TokenKind.Window)
            stmt.Window = ParseWindowClause();

        // optional EMIT CHANGES
        if (Current.Kind == TokenKind.Emit)
        {
            Advance();
            Expect(TokenKind.Changes);
            stmt.EmitChanges = true;
        }

        // optional trailing semicolon
        if (Current.Kind == TokenKind.Semicolon)
            Advance();

        return stmt;
    }

    // ─── CREATE ─────────────────────────────────────────────────────────

    private BeepQLStatement ParseCreate()
    {
        Expect(TokenKind.Create);

        if (Current.Kind == TokenKind.Stream)
        {
            Advance();
            string name = ExpectIdentifierValue();
            Expect(TokenKind.As);
            var sel = ParseSelect();
            if (Current.Kind == TokenKind.Semicolon) Advance();
            return new CreateStreamStatement { StreamName = name, Query = sel };
        }

        if (Current.Kind == TokenKind.MaterializedView)
        {
            // MATERIALIZED VIEW  or just VIEW
            string kw = Current.Value;
            Advance();
            if (string.Equals(kw, "MATERIALIZED", StringComparison.OrdinalIgnoreCase))
            {
                // expect VIEW
                if (Current.Kind == TokenKind.MaterializedView)
                    Advance();
            }

            string name = ExpectIdentifierValue();
            Expect(TokenKind.As);
            var sel = ParseSelect();
            if (Current.Kind == TokenKind.Semicolon) Advance();
            return new CreateMaterializedViewStatement { ViewName = name, Query = sel };
        }

        throw Error("Expected STREAM or MATERIALIZED VIEW after CREATE.");
    }

    // ─── DROP ───────────────────────────────────────────────────────────

    private DropStatement ParseDrop()
    {
        Expect(TokenKind.Drop);

        if (Current.Kind == TokenKind.Stream)
        {
            Advance();
            string name = ExpectIdentifierValue();
            if (Current.Kind == TokenKind.Semicolon) Advance();
            return new DropStatement { TargetKind = DropTargetKind.Stream, Name = name };
        }

        if (Current.Kind == TokenKind.MaterializedView)
        {
            string kw = Current.Value;
            Advance();
            if (string.Equals(kw, "MATERIALIZED", StringComparison.OrdinalIgnoreCase)
                && Current.Kind == TokenKind.MaterializedView)
                Advance();

            string name = ExpectIdentifierValue();
            if (Current.Kind == TokenKind.Semicolon) Advance();
            return new DropStatement { TargetKind = DropTargetKind.MaterializedView, Name = name };
        }

        throw Error("Expected STREAM or MATERIALIZED VIEW after DROP.");
    }

    // ─── Select columns ─────────────────────────────────────────────────

    private List<SelectColumn> ParseSelectColumns()
    {
        var cols = new List<SelectColumn>();
        cols.Add(ParseSelectColumn());
        while (Current.Kind == TokenKind.Comma)
        {
            Advance();
            cols.Add(ParseSelectColumn());
        }
        return cols;
    }

    private SelectColumn ParseSelectColumn()
    {
        var expr = ParseExpression();
        string? alias = null;
        if (Current.Kind == TokenKind.As)
        {
            Advance();
            alias = ExpectIdentifierValue();
        }
        else if (Current.Kind == TokenKind.Identifier && !IsReserved(Current))
        {
            alias = ExpectIdentifierValue();
        }
        return new SelectColumn { Expression = expr, Alias = alias };
    }

    // ─── FROM clause ────────────────────────────────────────────────────

    private FromClause ParseFromClause()
    {
        string source = ExpectIdentifierValue();
        string? alias = null;
        if (Current.Kind == TokenKind.Identifier && !IsReserved(Current))
            alias = ExpectIdentifierValue();
        return new FromClause { Source = source, Alias = alias };
    }

    // ─── JOIN clause ────────────────────────────────────────────────────

    private JoinClause ParseJoinClause()
    {
        // skip LEFT / INNER if present
        if (Current.Kind == TokenKind.Left || Current.Kind == TokenKind.Inner)
            Advance();
        Expect(TokenKind.Join);

        string source = ExpectIdentifierValue();
        string? alias = null;
        if (Current.Kind == TokenKind.Identifier && !IsReserved(Current))
            alias = ExpectIdentifierValue();

        TimeSpan? within = null;
        if (Current.Kind == TokenKind.Within)
        {
            Advance();
            within = ParseTimeSpan();
        }

        Expect(TokenKind.On);
        var cond = ParseExpression();

        return new JoinClause
        {
            Source    = source,
            Alias     = alias,
            Condition = cond,
            Within    = within
        };
    }

    // ─── WINDOW clause ──────────────────────────────────────────────────

    private WindowClause ParseWindowClause()
    {
        Expect(TokenKind.Window);
        var wc = new WindowClause();

        switch (Current.Kind)
        {
            case TokenKind.Tumbling:
                wc.Kind = WindowKind.Tumbling;
                Advance();
                Expect(TokenKind.LParen);
                Expect(TokenKind.Size);
                wc.Size = ParseTimeSpan();
                Expect(TokenKind.RParen);
                break;

            case TokenKind.Hopping:
                wc.Kind = WindowKind.Hopping;
                Advance();
                Expect(TokenKind.LParen);
                Expect(TokenKind.Size);
                wc.Size = ParseTimeSpan();
                if (Current.Kind == TokenKind.Comma) Advance();
                Expect(TokenKind.Advance);
                wc.Advance = ParseTimeSpan();
                Expect(TokenKind.RParen);
                break;

            case TokenKind.Sliding:
                wc.Kind = WindowKind.Sliding;
                Advance();
                Expect(TokenKind.LParen);
                Expect(TokenKind.Size);
                wc.Size = ParseTimeSpan();
                Expect(TokenKind.RParen);
                break;

            case TokenKind.Session:
                wc.Kind = WindowKind.Session;
                Advance();
                Expect(TokenKind.LParen);
                Expect(TokenKind.Gap);
                wc.Gap  = ParseTimeSpan();
                wc.Size = wc.Gap.Value; // session "size" = gap
                Expect(TokenKind.RParen);
                break;

            default:
                throw Error($"Expected TUMBLING, HOPPING, SLIDING, or SESSION after WINDOW.");
        }

        return wc;
    }

    // ─── Expression parsing (precedence climbing) ───────────────────────

    private Expression ParseExpression() => ParseOr();

    private Expression ParseOr()
    {
        var left = ParseAnd();
        while (Current.Kind == TokenKind.Or)
        {
            Advance();
            var right = ParseAnd();
            left = new BinaryExpression { Left = left, Operator = BinaryOp.Or, Right = right };
        }
        return left;
    }

    private Expression ParseAnd()
    {
        var left = ParseNot();
        while (Current.Kind == TokenKind.And)
        {
            Advance();
            var right = ParseNot();
            left = new BinaryExpression { Left = left, Operator = BinaryOp.And, Right = right };
        }
        return left;
    }

    private Expression ParseNot()
    {
        if (Current.Kind == TokenKind.Not)
        {
            Advance();
            var operand = ParseNot();
            return new UnaryExpression { Operator = UnaryOp.Not, Operand = operand };
        }
        return ParseComparison();
    }

    private Expression ParseComparison()
    {
        var left = ParseAddSub();
        BinaryOp? op = Current.Kind switch
        {
            TokenKind.Eq  => BinaryOp.Eq,
            TokenKind.Neq => BinaryOp.Neq,
            TokenKind.Lt  => BinaryOp.Lt,
            TokenKind.Lte => BinaryOp.Lte,
            TokenKind.Gt  => BinaryOp.Gt,
            TokenKind.Gte => BinaryOp.Gte,
            TokenKind.Like => BinaryOp.Like,
            _ => null
        };
        if (op is not null)
        {
            Advance();
            var right = ParseAddSub();
            return new BinaryExpression { Left = left, Operator = op.Value, Right = right };
        }
        return left;
    }

    private Expression ParseAddSub()
    {
        var left = ParseMulDiv();
        while (Current.Kind == TokenKind.Plus || Current.Kind == TokenKind.Minus)
        {
            var op = Current.Kind == TokenKind.Plus ? BinaryOp.Add : BinaryOp.Sub;
            Advance();
            left = new BinaryExpression { Left = left, Operator = op, Right = ParseMulDiv() };
        }
        return left;
    }

    private Expression ParseMulDiv()
    {
        var left = ParseUnary();
        while (Current.Kind == TokenKind.Star || Current.Kind == TokenKind.Slash || Current.Kind == TokenKind.Percent)
        {
            var op = Current.Kind switch
            {
                TokenKind.Star    => BinaryOp.Mul,
                TokenKind.Slash   => BinaryOp.Div,
                TokenKind.Percent => BinaryOp.Mod,
                _ => throw Error("unexpected")
            };
            Advance();
            left = new BinaryExpression { Left = left, Operator = op, Right = ParseUnary() };
        }
        return left;
    }

    private Expression ParseUnary()
    {
        if (Current.Kind == TokenKind.Minus)
        {
            Advance();
            return new UnaryExpression { Operator = UnaryOp.Negate, Operand = ParsePrimary() };
        }
        return ParsePrimary();
    }

    private Expression ParsePrimary()
    {
        // Parenthesised
        if (Current.Kind == TokenKind.LParen)
        {
            Advance();
            var expr = ParseExpression();
            Expect(TokenKind.RParen);
            return expr;
        }

        // Aggregate: COUNT(*), SUM(x), etc.
        var agg = TryParseAggregate();
        if (agg is not null) return agg;

        // Wildcard *
        if (Current.Kind == TokenKind.Star)
        {
            Advance();
            return new WildcardExpression();
        }

        // Literals
        if (Current.Kind == TokenKind.NumberLiteral)
        {
            double v = double.Parse(Current.Value, System.Globalization.CultureInfo.InvariantCulture);
            Advance();
            return new LiteralExpression { Value = v };
        }
        if (Current.Kind == TokenKind.StringLiteral)
        {
            string v = Current.Value;
            Advance();
            return new LiteralExpression { Value = v };
        }
        if (Current.Kind == TokenKind.BoolLiteral)
        {
            bool v = string.Equals(Current.Value, "true", StringComparison.OrdinalIgnoreCase);
            Advance();
            return new LiteralExpression { Value = v };
        }
        if (Current.Kind == TokenKind.NullLiteral)
        {
            Advance();
            return new LiteralExpression { Value = null };
        }

        // Identifier (possibly qualified: alias.col, or function call)
        if (Current.Kind == TokenKind.Identifier)
        {
            string first = Current.Value;
            Advance();

            // function call: foo(...)
            if (Current.Kind == TokenKind.LParen)
            {
                Advance();
                var args = new List<Expression>();
                if (Current.Kind != TokenKind.RParen)
                {
                    args.Add(ParseExpression());
                    while (Current.Kind == TokenKind.Comma)
                    {
                        Advance();
                        args.Add(ParseExpression());
                    }
                }
                Expect(TokenKind.RParen);
                return new FunctionCallExpression { FunctionName = first, Arguments = args };
            }

            // qualified: alias.col / alias.*
            if (Current.Kind == TokenKind.Dot)
            {
                Advance();
                if (Current.Kind == TokenKind.Star)
                {
                    Advance();
                    return new WildcardExpression { TableAlias = first };
                }
                string col = ExpectIdentifierValue();
                return new ColumnRefExpression { TableAlias = first, ColumnName = col };
            }

            return new ColumnRefExpression { ColumnName = first };
        }

        throw Error($"Unexpected token '{Current.Value}' in expression.");
    }

    private AggregateExpression? TryParseAggregate()
    {
        AggregateKind? kind = Current.Kind switch
        {
            TokenKind.Count         => AggregateKind.Count,
            TokenKind.Sum           => AggregateKind.Sum,
            TokenKind.Avg           => AggregateKind.Avg,
            TokenKind.Min           => AggregateKind.Min,
            TokenKind.Max           => AggregateKind.Max,
            TokenKind.DistinctCount => AggregateKind.DistinctCount,
            _ => null
        };

        if (kind is null) return null;
        if (Peek(1).Kind != TokenKind.LParen) return null;

        Advance(); // aggregate name
        Expect(TokenKind.LParen);
        var arg = ParseExpression();
        Expect(TokenKind.RParen);
        return new AggregateExpression { Kind = kind.Value, Argument = arg };
    }

    // ─── TimeSpan parsing: "1 HOUR", "30 MINUTE", "5 SECOND", "2 DAY" ──

    private TimeSpan ParseTimeSpan()
    {
        if (Current.Kind != TokenKind.NumberLiteral)
            throw Error("Expected numeric value for time span.");
        double val = double.Parse(Current.Value, System.Globalization.CultureInfo.InvariantCulture);
        Advance();

        TimeSpan ts = Current.Kind switch
        {
            TokenKind.Day    => TimeSpan.FromDays(val),
            TokenKind.Hour   => TimeSpan.FromHours(val),
            TokenKind.Minute => TimeSpan.FromMinutes(val),
            TokenKind.Second => TimeSpan.FromSeconds(val),
            _ => throw Error($"Expected time unit (DAY/HOUR/MINUTE/SECOND), got '{Current.Value}'.")
        };
        Advance();
        return ts;
    }

    // ─── Helper: expression list for GROUP BY ───────────────────────────

    private List<Expression> ParseExpressionList()
    {
        var list = new List<Expression>();
        list.Add(ParseExpression());
        while (Current.Kind == TokenKind.Comma)
        {
            Advance();
            list.Add(ParseExpression());
        }
        return list;
    }

    // ─── Token helpers ──────────────────────────────────────────────────

    private Token Current => _pos < _tokens.Count ? _tokens[_pos] : new Token(TokenKind.Eof, "", _pos);

    private Token Peek(int offset)
    {
        int idx = _pos + offset;
        return idx < _tokens.Count ? _tokens[idx] : new Token(TokenKind.Eof, "", idx);
    }

    private Token Advance()
    {
        var t = Current;
        _pos++;
        return t;
    }

    private void Expect(TokenKind kind)
    {
        if (Current.Kind != kind)
            throw Error($"Expected {kind}, got '{Current.Value}'.");
        Advance();
    }

    private string ExpectIdentifierValue()
    {
        if (Current.Kind != TokenKind.Identifier)
            throw Error($"Expected identifier, got '{Current.Value}' ({Current.Kind}).");
        string val = Current.Value;
        Advance();
        return val;
    }

    private void ExpectIdentifier(string expected)
    {
        if (Current.Kind != TokenKind.Identifier ||
            !string.Equals(Current.Value, expected, StringComparison.OrdinalIgnoreCase))
            throw Error($"Expected '{expected}', got '{Current.Value}'.");
        Advance();
    }

    private static bool IsReserved(Token t) =>
        t.Kind != TokenKind.Identifier && t.Kind != TokenKind.Eof;

    private BeepQLParseException Error(string message) =>
        new($"Parse error at position {Current.Pos}: {message}");
}

public sealed class BeepQLParseException : Exception
{
    public BeepQLParseException(string message) : base(message) { }
}

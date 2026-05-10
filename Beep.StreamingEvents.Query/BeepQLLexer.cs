// ───────────────────────────────────────────────────────────────
//  BeepQL Lexer — tokeniser for the SQL-like query language
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TheTechIdea.Beep.StreamandEvents.QuerySyntax;

// ─── Token types ────────────────────────────────────────────────────────

public enum TokenKind
{
    // Literals / identifiers
    Identifier, StringLiteral, NumberLiteral, BoolLiteral, NullLiteral,

    // Operators
    Star, Dot, Comma, Semicolon,
    LParen, RParen,
    Eq, Neq, Lt, Lte, Gt, Gte,
    Plus, Minus, Slash, Percent,

    // Keywords
    Select, From, Where, As, On,
    And, Or, Not,
    GroupBy, OrderBy, Having,
    Join, Within, Left, Inner,
    Create, Stream, MaterializedView, Drop, Explain,
    Window, Tumbling, Hopping, Sliding, Session,
    Size, Advance, Gap,
    Emit, Changes,
    Count, Sum, Avg, Min, Max, DistinctCount,
    Like, In, Between, Is,
    Hour, Minute, Second, Day,
    Limit, Offset,
    True, False, Null,

    // Meta
    Eof, Unknown
}

public readonly struct Token
{
    public TokenKind Kind  { get; }
    public string    Value { get; }
    public int       Pos   { get; }

    public Token(TokenKind kind, string value, int pos)
    {
        Kind  = kind;
        Value = value;
        Pos   = pos;
    }

    public override string ToString() => $"[{Kind}] '{Value}' @{Pos}";
}

// ─── Lexer ──────────────────────────────────────────────────────────────

public sealed class BeepQLLexer
{
    private static readonly Dictionary<string, TokenKind> s_keywords =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SELECT"]   = TokenKind.Select,
            ["FROM"]     = TokenKind.From,
            ["WHERE"]    = TokenKind.Where,
            ["AS"]       = TokenKind.As,
            ["ON"]       = TokenKind.On,
            ["AND"]      = TokenKind.And,
            ["OR"]       = TokenKind.Or,
            ["NOT"]      = TokenKind.Not,
            ["GROUP"]    = TokenKind.GroupBy,     // "GROUP BY" handled in parser
            ["ORDER"]    = TokenKind.OrderBy,     // "ORDER BY" handled in parser
            ["HAVING"]   = TokenKind.Having,
            ["JOIN"]     = TokenKind.Join,
            ["WITHIN"]   = TokenKind.Within,
            ["LEFT"]     = TokenKind.Left,
            ["INNER"]    = TokenKind.Inner,
            ["CREATE"]   = TokenKind.Create,
            ["STREAM"]   = TokenKind.Stream,
            ["MATERIALIZED"] = TokenKind.MaterializedView, // "MATERIALIZED VIEW" in parser
            ["VIEW"]     = TokenKind.MaterializedView,
            ["DROP"]     = TokenKind.Drop,
            ["EXPLAIN"]  = TokenKind.Explain,
            ["WINDOW"]   = TokenKind.Window,
            ["TUMBLING"] = TokenKind.Tumbling,
            ["HOPPING"]  = TokenKind.Hopping,
            ["SLIDING"]  = TokenKind.Sliding,
            ["SESSION"]  = TokenKind.Session,
            ["SIZE"]     = TokenKind.Size,
            ["ADVANCE"]  = TokenKind.Advance,
            ["GAP"]      = TokenKind.Gap,
            ["EMIT"]     = TokenKind.Emit,
            ["CHANGES"]  = TokenKind.Changes,
            ["COUNT"]    = TokenKind.Count,
            ["SUM"]      = TokenKind.Sum,
            ["AVG"]      = TokenKind.Avg,
            ["MIN"]      = TokenKind.Min,
            ["MAX"]      = TokenKind.Max,
            ["DISTINCT_COUNT"] = TokenKind.DistinctCount,
            ["LIKE"]     = TokenKind.Like,
            ["IN"]       = TokenKind.In,
            ["BETWEEN"]  = TokenKind.Between,
            ["IS"]       = TokenKind.Is,
            ["HOUR"]     = TokenKind.Hour,
            ["MINUTE"]   = TokenKind.Minute,
            ["SECOND"]   = TokenKind.Second,
            ["DAY"]      = TokenKind.Day,
            ["LIMIT"]    = TokenKind.Limit,
            ["OFFSET"]   = TokenKind.Offset,
            ["TRUE"]     = TokenKind.True,
            ["FALSE"]    = TokenKind.False,
            ["NULL"]     = TokenKind.Null,
        };

    private readonly string _input;
    private int _pos;

    public BeepQLLexer(string input)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _pos   = 0;
    }

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();
        while (true)
        {
            var t = NextToken();
            tokens.Add(t);
            if (t.Kind == TokenKind.Eof) break;
        }
        return tokens;
    }

    private Token NextToken()
    {
        SkipWhitespace();
        if (_pos >= _input.Length)
            return new Token(TokenKind.Eof, string.Empty, _pos);

        int start = _pos;
        char c = _input[_pos];

        // Single-char tokens
        switch (c)
        {
            case '*': _pos++; return new Token(TokenKind.Star, "*", start);
            case '.': _pos++; return new Token(TokenKind.Dot, ".", start);
            case ',': _pos++; return new Token(TokenKind.Comma, ",", start);
            case ';': _pos++; return new Token(TokenKind.Semicolon, ";", start);
            case '(': _pos++; return new Token(TokenKind.LParen, "(", start);
            case ')': _pos++; return new Token(TokenKind.RParen, ")", start);
            case '+': _pos++; return new Token(TokenKind.Plus, "+", start);
            case '-': _pos++; return new Token(TokenKind.Minus, "-", start);
            case '/': _pos++; return new Token(TokenKind.Slash, "/", start);
            case '%': _pos++; return new Token(TokenKind.Percent, "%", start);
            case '=': _pos++; return new Token(TokenKind.Eq, "=", start);
        }

        // Two-char operators
        if (c == '!' && Peek(1) == '=') { _pos += 2; return new Token(TokenKind.Neq, "!=", start); }
        if (c == '<' && Peek(1) == '=') { _pos += 2; return new Token(TokenKind.Lte, "<=", start); }
        if (c == '>' && Peek(1) == '=') { _pos += 2; return new Token(TokenKind.Gte, ">=", start); }
        if (c == '<' && Peek(1) == '>') { _pos += 2; return new Token(TokenKind.Neq, "<>", start); }
        if (c == '<') { _pos++; return new Token(TokenKind.Lt, "<", start); }
        if (c == '>') { _pos++; return new Token(TokenKind.Gt, ">", start); }

        // String literal (single-quoted)
        if (c == '\'')
            return ReadStringLiteral(start);

        // Number literal
        if (char.IsDigit(c))
            return ReadNumber(start);

        // Identifier or keyword
        if (char.IsLetter(c) || c == '_')
            return ReadIdentifierOrKeyword(start);

        // Unknown
        _pos++;
        return new Token(TokenKind.Unknown, c.ToString(), start);
    }

    private Token ReadStringLiteral(int start)
    {
        _pos++; // skip opening '
        var sb = new StringBuilder();
        while (_pos < _input.Length)
        {
            char c = _input[_pos];
            if (c == '\'')
            {
                if (Peek(1) == '\'') // escaped ''
                {
                    sb.Append('\'');
                    _pos += 2;
                }
                else
                {
                    _pos++; // skip closing '
                    break;
                }
            }
            else
            {
                sb.Append(c);
                _pos++;
            }
        }
        return new Token(TokenKind.StringLiteral, sb.ToString(), start);
    }

    private Token ReadNumber(int start)
    {
        while (_pos < _input.Length && (char.IsDigit(_input[_pos]) || _input[_pos] == '.'))
            _pos++;
        string val = _input.Substring(start, _pos - start);
        return new Token(TokenKind.NumberLiteral, val, start);
    }

    private Token ReadIdentifierOrKeyword(int start)
    {
        while (_pos < _input.Length && (char.IsLetterOrDigit(_input[_pos]) || _input[_pos] == '_'))
            _pos++;
        string word = _input.Substring(start, _pos - start);

        if (s_keywords.TryGetValue(word, out var kw))
        {
            // TRUE / FALSE → BoolLiteral
            if (kw == TokenKind.True || kw == TokenKind.False)
                return new Token(TokenKind.BoolLiteral, word, start);
            if (kw == TokenKind.Null)
                return new Token(TokenKind.NullLiteral, word, start);
            return new Token(kw, word, start);
        }

        return new Token(TokenKind.Identifier, word, start);
    }

    private void SkipWhitespace()
    {
        while (_pos < _input.Length && char.IsWhiteSpace(_input[_pos]))
            _pos++;
        // Skip line comments --
        if (_pos + 1 < _input.Length && _input[_pos] == '-' && _input[_pos + 1] == '-')
        {
            while (_pos < _input.Length && _input[_pos] != '\n')
                _pos++;
            SkipWhitespace();
        }
    }

    private char Peek(int offset)
    {
        int idx = _pos + offset;
        return idx < _input.Length ? _input[idx] : '\0';
    }
}

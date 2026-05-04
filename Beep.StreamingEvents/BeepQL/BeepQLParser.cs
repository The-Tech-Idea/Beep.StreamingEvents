// ───────────────────────────────────────────────────────────────
//  BeepQL Parser — parses SQL-like streaming query strings into
//  a structured query model for the executor.
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Text;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

/// <summary>
/// Parsed BeepQL query representation.
/// </summary>
public sealed class ParsedQuery
{
    public QueryMode Mode { get; set; } = QueryMode.Pull;
    public string Source { get; set; } = string.Empty;
    public List<SelectColumn> Columns { get; set; } = new();
    public bool IsSelectStar { get; set; }
    public WhereClause? Where { get; set; }
    public GroupByClause? GroupBy { get; set; }
    public OrderByClause? OrderBy { get; set; }
    public WindowClause? Window { get; set; }
    public string? OutputTopic { get; set; }
    public int? Limit { get; set; }
}

public sealed class SelectColumn
{
    public string Expression { get; set; } = string.Empty;
    public string? Alias { get; set; }
}

public abstract class WhereClause
{
    public string Raw { get; set; } = string.Empty;
}

public sealed class SimpleWhereClause : WhereClause
{
    public string Column { get; set; } = string.Empty;
    public string Operator { get; set; } = string.Empty;
    public object? Value { get; set; }
}

public sealed class CompoundWhereClause : WhereClause
{
    public string LogicalOperator { get; set; } = "AND";
    public List<WhereClause> Conditions { get; set; } = new();
}

public sealed class GroupByClause
{
    public List<string> Columns { get; set; } = new();
}

public sealed class OrderByClause
{
    public string Column { get; set; } = string.Empty;
    public bool Ascending { get; set; } = true;
}

public sealed class WindowClause
{
    public WindowType Type { get; set; }
    public TimeSpan Duration { get; set; }
    public TimeSpan? AdvanceBy { get; set; }
}

public enum WindowType { Tumbling, Hopping, Session }

/// <summary>
/// Recursive descent parser for BeepQL.
/// Supports: SELECT, FROM, WHERE, GROUP BY, ORDER BY, EMIT CHANGES, INTO, LIMIT
/// </summary>
public static class BeepQLParser
{
    /// <summary>
    /// Parses a BeepQL query string into a <see cref="ParsedQuery"/>.
    /// </summary>
    /// <param name="ql">The BeepQL query string.</param>
    /// <returns>The parsed query.</returns>
    /// <exception cref="BeepQLParseException">Thrown when the query cannot be parsed.</exception>
    public static ParsedQuery Parse(string ql)
    {
        if (string.IsNullOrWhiteSpace(ql))
            throw new BeepQLParseException("Empty query string");

        var tokenizer = new Tokenizer(ql);
        var tokens = tokenizer.Tokenize();
        var parser = new Parser(tokens);
        return parser.ParseQuery();
    }
}

internal sealed class Token
{
    public TokenType Type { get; set; }
    public string Value { get; set; } = string.Empty;
    public int Position { get; set; }
}

internal enum TokenType
{
    Keyword, Identifier, String, Number, Operator, Comma, Star, Dot, LParen, RParen, EOF
}

internal sealed class Tokenizer
{
    private readonly string _input;
    private int _pos;

    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "FROM", "WHERE", "GROUP", "BY", "ORDER", "ASC", "DESC",
        "AND", "OR", "NOT", "IN", "LIKE", "IS", "NULL", "AS",
        "EMIT", "CHANGES", "INTO", "LIMIT", "OFFSET",
        "TUMBLING", "HOPPING", "SESSION", "WINDOW", "SIZE", "ADVANCE", "BY",
        "COUNT", "SUM", "AVG", "MIN", "MAX", "FIRST", "LAST",
        "CREATE", "STREAM", "TABLE", "INSERT", "UPDATE", "DELETE"
    };

    public Tokenizer(string input) => _input = input;

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();

        while (_pos < _input.Length)
        {
            SkipWhitespace();
            if (_pos >= _input.Length) break;

            char c = _input[_pos];

            if (char.IsLetter(c) || c == '_')
            {
                tokens.Add(ReadIdentifier());
            }
            else if (char.IsDigit(c) || (c == '-' && _pos + 1 < _input.Length && char.IsDigit(_input[_pos + 1])))
            {
                tokens.Add(ReadNumber());
            }
            else if (c == '\'')
            {
                tokens.Add(ReadString());
            }
            else
            {
                tokens.Add(ReadSymbol(c));
            }
        }

        tokens.Add(new Token { Type = TokenType.EOF, Value = "", Position = _pos });
        return tokens;
    }

    private void SkipWhitespace()
    {
        while (_pos < _input.Length && char.IsWhiteSpace(_input[_pos]))
            _pos++;
    }

    private Token ReadIdentifier()
    {
        int start = _pos;
        while (_pos < _input.Length && (char.IsLetterOrDigit(_input[_pos]) || _input[_pos] == '_'))
            _pos++;

        string value = _input.Substring(start, _pos - start);
        return new Token
        {
            Type = Keywords.Contains(value) ? TokenType.Keyword : TokenType.Identifier,
            Value = value,
            Position = start
        };
    }

    private Token ReadNumber()
    {
        int start = _pos;
        if (_input[_pos] == '-') _pos++;
        while (_pos < _input.Length && char.IsDigit(_input[_pos]))
            _pos++;

        // Check for time unit suffix
        if (_pos < _input.Length && (char.IsLetter(_input[_pos])))
        {
            while (_pos < _input.Length && char.IsLetter(_input[_pos]))
                _pos++;
        }

        return new Token
        {
            Type = TokenType.Number,
            Value = _input.Substring(start, _pos - start),
            Position = start
        };
    }

    private Token ReadString()
    {
        int start = _pos++; // skip opening quote
        var sb = new StringBuilder();

        while (_pos < _input.Length && _input[_pos] != '\'')
        {
            if (_input[_pos] == '\\' && _pos + 1 < _input.Length)
            {
                _pos++;
                sb.Append(_input[_pos] switch
                {
                    'n' => '\n',
                    't' => '\t',
                    '\\' => '\\',
                    '\'' => '\'',
                    _ => _input[_pos]
                });
            }
            else
            {
                sb.Append(_input[_pos]);
            }
            _pos++;
        }

        if (_pos < _input.Length) _pos++; // skip closing quote

        return new Token
        {
            Type = TokenType.String,
            Value = sb.ToString(),
            Position = start
        };
    }

    private Token ReadSymbol(char c)
    {
        int pos = _pos++;
        return c switch
        {
            ',' => new Token { Type = TokenType.Comma, Value = ",", Position = pos },
            '*' => new Token { Type = TokenType.Star, Value = "*", Position = pos },
            '.' => new Token { Type = TokenType.Dot, Value = ".", Position = pos },
            '(' => new Token { Type = TokenType.LParen, Value = "(", Position = pos },
            ')' => new Token { Type = TokenType.RParen, Value = ")", Position = pos },
            '=' => new Token { Type = TokenType.Operator, Value = "=", Position = pos },
            '!' when _pos < _input.Length && _input[_pos] == '=' =>
                new Token { Type = TokenType.Operator, Value = "!=", Position = pos++ },
            '<' when _pos < _input.Length && _input[_pos] == '=' =>
                new Token { Type = TokenType.Operator, Value = "<=", Position = pos++ },
            '>' when _pos < _input.Length && _input[_pos] == '=' =>
                new Token { Type = TokenType.Operator, Value = ">=", Position = pos++ },
            '<' or '>' =>
                new Token { Type = TokenType.Operator, Value = c.ToString(), Position = pos },
            _ => new Token { Type = TokenType.Identifier, Value = c.ToString(), Position = pos }
        };
    }
}

internal sealed class Parser
{
    private readonly List<Token> _tokens;
    private int _pos;

    public Parser(List<Token> tokens)
    {
        _tokens = tokens;
        _pos = 0;
    }

    private Token Current => _pos < _tokens.Count ? _tokens[_pos] : _tokens[^1];
    private Token Peek(int offset = 1) => _pos + offset < _tokens.Count ? _tokens[_pos + offset] : _tokens[^1];

    private void Advance() => _pos++;

    private bool Match(TokenType type, string? value = null)
    {
        if (Current.Type == type && (value == null || Current.Value.Equals(value, StringComparison.OrdinalIgnoreCase)))
        {
            Advance();
            return true;
        }
        return false;
    }

    private Token Expect(TokenType type, string? value = null)
    {
        if (Current.Type != type || (value != null && !Current.Value.Equals(value, StringComparison.OrdinalIgnoreCase)))
        {
            string expected = value ?? type.ToString();
            throw new BeepQLParseException($"Expected {expected} at position {Current.Position}, got {Current.Value}");
        }
        var token = Current;
        Advance();
        return token;
    }

    public ParsedQuery ParseQuery()
    {
        var query = new ParsedQuery();

        // SELECT
        Expect(TokenType.Keyword, "SELECT");
        ParseSelectColumns(query);

        // FROM
        Expect(TokenType.Keyword, "FROM");
        query.Source = Expect(TokenType.Identifier).Value;

        // Optional clauses
        while (Current.Type != TokenType.EOF)
        {
            if (Current.Type == TokenType.Keyword)
            {
                switch (Current.Value.ToUpperInvariant())
                {
                    case "WHERE":
                        ParseWhere(query);
                        break;
                    case "GROUP":
                        ParseGroupBy(query);
                        break;
                    case "ORDER":
                        ParseOrderBy(query);
                        break;
                    case "WINDOW":
                        ParseWindow(query);
                        break;
                    case "EMIT":
                        ParseEmit(query);
                        break;
                    case "INTO":
                        ParseInto(query);
                        break;
                    case "LIMIT":
                        ParseLimit(query);
                        break;
                    default:
                        throw new BeepQLParseException($"Unexpected keyword: {Current.Value}");
                }
            }
            else
            {
                throw new BeepQLParseException($"Unexpected token: {Current.Value}");
            }
        }

        return query;
    }

    private void ParseSelectColumns(ParsedQuery query)
    {
        if (Match(TokenType.Star))
        {
            query.IsSelectStar = true;
            return;
        }

        do
        {
            var column = ParseSelectColumn();
            query.Columns.Add(column);
        }
        while (Match(TokenType.Comma));
    }

    private SelectColumn ParseSelectColumn()
    {
        var column = new SelectColumn();

        // Read expression (could be function call, column name, or *)
        if (Current.Type == TokenType.Star)
        {
            column.Expression = "*";
            Advance();
        }
        else
        {
            column.Expression = ReadExpression();
        }

        // Optional alias
        if (Match(TokenType.Keyword, "AS"))
        {
            column.Alias = Expect(TokenType.Identifier).Value;
        }

        return column;
    }

    private string ReadExpression()
    {
        var sb = new StringBuilder();

        while (Current.Type != TokenType.EOF &&
               Current.Type != TokenType.Comma &&
               !(Current.Type == TokenType.Keyword &&
                 new[] { "FROM", "WHERE", "GROUP", "ORDER", "WINDOW", "EMIT", "INTO", "LIMIT" }.Contains(Current.Value.ToUpperInvariant())))
        {
            sb.Append(Current.Value);
            Advance();
        }

        return sb.ToString().Trim();
    }

    private void ParseWhere(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "WHERE");
        query.Where = ParseWhereExpression();
    }

    private WhereClause ParseWhereExpression()
    {
        var left = ParseSimpleCondition();

        if (Current.Type == TokenType.Keyword && (Current.Value.Equals("AND", StringComparison.OrdinalIgnoreCase) ||
                                                   Current.Value.Equals("OR", StringComparison.OrdinalIgnoreCase)))
        {
            var compound = new CompoundWhereClause
            {
                LogicalOperator = Current.Value.ToUpperInvariant(),
                Conditions = { left }
            };
            Advance();
            compound.Conditions.Add(ParseWhereExpression());
            return compound;
        }

        return left;
    }

    private SimpleWhereClause ParseSimpleCondition()
    {
        var condition = new SimpleWhereClause();

        if (Match(TokenType.Keyword, "NOT"))
        {
            condition.Column = "NOT";
        }
        else
        {
            condition.Column = Expect(TokenType.Identifier).Value;
        }

        // Handle column.column syntax
        while (Match(TokenType.Dot))
        {
            condition.Column += "." + Expect(TokenType.Identifier).Value;
        }

        condition.Operator = Expect(TokenType.Operator).Value;

        if (Current.Type == TokenType.Keyword && Current.Value.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            condition.Value = null;
            Advance();
        }
        else if (Current.Type == TokenType.String)
        {
            condition.Value = Current.Value;
            Advance();
        }
        else if (Current.Type == TokenType.Number)
        {
            if (int.TryParse(Current.Value, out int intValue))
                condition.Value = intValue;
            else if (long.TryParse(Current.Value, out long longValue))
                condition.Value = longValue;
            else if (double.TryParse(Current.Value, out double doubleValue))
                condition.Value = doubleValue;
            Advance();
        }
        else
        {
            condition.Value = Current.Value;
            Advance();
        }

        condition.Raw = $"{condition.Column} {condition.Operator} {condition.Value}";
        return condition;
    }

    private void ParseGroupBy(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "GROUP");
        Expect(TokenType.Keyword, "BY");

        query.GroupBy = new GroupByClause();
        do
        {
            query.GroupBy.Columns.Add(Expect(TokenType.Identifier).Value);
        }
        while (Match(TokenType.Comma));
    }

    private void ParseOrderBy(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "ORDER");
        Expect(TokenType.Keyword, "BY");

        query.OrderBy = new OrderByClause
        {
            Column = Expect(TokenType.Identifier).Value,
            Ascending = true
        };

        if (Match(TokenType.Keyword, "ASC"))
            query.OrderBy.Ascending = true;
        else if (Match(TokenType.Keyword, "DESC"))
            query.OrderBy.Ascending = false;
    }

    private void ParseWindow(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "WINDOW");

        query.Window = new WindowClause();

        if (Match(TokenType.Keyword, "TUMBLING"))
            query.Window.Type = WindowType.Tumbling;
        else if (Match(TokenType.Keyword, "HOPPING"))
            query.Window.Type = WindowType.Hopping;
        else if (Match(TokenType.Keyword, "SESSION"))
            query.Window.Type = WindowType.Session;
        else
            throw new BeepQLParseException("Expected window type: TUMBLING, HOPPING, or SESSION");

        Expect(TokenType.Keyword, "SIZE");
        query.Window.Duration = ParseDuration();

        if (query.Window.Type == WindowType.Hopping && Match(TokenType.Keyword, "ADVANCE"))
        {
            Expect(TokenType.Keyword, "BY");
            query.Window.AdvanceBy = ParseDuration();
        }
    }

    private TimeSpan ParseDuration()
    {
        string value = Expect(TokenType.Number).Value;

        // Extract numeric part and unit
        int i = 0;
        while (i < value.Length && (char.IsDigit(value[i]) || value[i] == '-'))
            i++;

        string numPart = value.Substring(0, i);
        string unit = value.Substring(i).ToUpperInvariant();

        int duration = int.Parse(numPart);

        return unit switch
        {
            "MS" => TimeSpan.FromMilliseconds(duration),
            "S" or "" => TimeSpan.FromSeconds(duration),
            "M" => TimeSpan.FromMinutes(duration),
            "H" => TimeSpan.FromHours(duration),
            "D" => TimeSpan.FromDays(duration),
            _ => throw new BeepQLParseException($"Unknown duration unit: {unit}")
        };
    }

    private void ParseEmit(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "EMIT");
        Expect(TokenType.Keyword, "CHANGES");
        query.Mode = QueryMode.Push;
    }

    private void ParseInto(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "INTO");
        query.OutputTopic = Expect(TokenType.Identifier).Value;
    }

    private void ParseLimit(ParsedQuery query)
    {
        Expect(TokenType.Keyword, "LIMIT");
        query.Limit = int.Parse(Expect(TokenType.Number).Value);
    }
}

/// <summary>
/// Exception thrown when a BeepQL query cannot be parsed.
/// </summary>
public sealed class BeepQLParseException : Exception
{
    public BeepQLParseException(string message) : base(message) { }
    public BeepQLParseException(string message, Exception inner) : base(message, inner) { }
}

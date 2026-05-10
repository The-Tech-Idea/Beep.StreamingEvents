// ───────────────────────────────────────────────────────────────
//  BeepQL AST — Abstract Syntax Tree nodes for the query engine
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.QuerySyntax;

// ─── Statements ─────────────────────────────────────────────────────────

/// <summary>Base for every BeepQL statement.</summary>
public abstract class BeepQLStatement { }

/// <summary>
/// SELECT ... FROM ... WHERE ... GROUP BY ... WINDOW ... [EMIT CHANGES]
/// </summary>
public sealed class SelectStatement : BeepQLStatement
{
    public List<SelectColumn>  Columns     { get; set; } = new();
    public FromClause          From        { get; set; } = default!;
    public JoinClause?         Join        { get; set; }
    public Expression?         Where       { get; set; }
    public List<Expression>    GroupBy     { get; set; } = new();
    public WindowClause?       Window      { get; set; }
    public bool                EmitChanges { get; set; }
}

/// <summary>
/// CREATE STREAM name AS SELECT ...
/// </summary>
public sealed class CreateStreamStatement : BeepQLStatement
{
    public string          StreamName { get; set; } = string.Empty;
    public SelectStatement Query      { get; set; } = default!;
}

/// <summary>
/// CREATE MATERIALIZED VIEW name AS SELECT ...
/// </summary>
public sealed class CreateMaterializedViewStatement : BeepQLStatement
{
    public string          ViewName { get; set; } = string.Empty;
    public SelectStatement Query    { get; set; } = default!;
}

/// <summary>DROP STREAM name / DROP MATERIALIZED VIEW name</summary>
public sealed class DropStatement : BeepQLStatement
{
    public DropTargetKind TargetKind { get; set; }
    public string         Name       { get; set; } = string.Empty;
}

/// <summary>EXPLAIN SELECT ...</summary>
public sealed class ExplainStatement : BeepQLStatement
{
    public SelectStatement Query { get; set; } = default!;
}

public enum DropTargetKind { Stream, MaterializedView }

// ─── Clauses ────────────────────────────────────────────────────────────

public sealed class FromClause
{
    public string  Source { get; set; } = string.Empty;
    public string? Alias  { get; set; }
}

public sealed class JoinClause
{
    public string     Source    { get; set; } = string.Empty;
    public string?    Alias     { get; set; }
    public Expression Condition { get; set; } = default!;
    public TimeSpan?  Within    { get; set; }
}

public sealed class WindowClause
{
    public WindowKind Kind { get; set; }
    public TimeSpan   Size { get; set; }
    /// <summary>Advance interval — used for HOPPING windows only.</summary>
    public TimeSpan?  Advance { get; set; }
    /// <summary>Gap timeout — used for SESSION windows only.</summary>
    public TimeSpan?  Gap { get; set; }
}

public enum WindowKind { Tumbling, Hopping, Sliding, Session }

// ─── Select Columns ─────────────────────────────────────────────────────

public sealed class SelectColumn
{
    public Expression Expression { get; set; } = default!;
    public string?    Alias      { get; set; }
}

// ─── Expressions ────────────────────────────────────────────────────────

public abstract class Expression { }

/// <summary>A column / field reference: <c>o.amount</c>, <c>customerId</c></summary>
public sealed class ColumnRefExpression : Expression
{
    public string? TableAlias { get; set; }
    public string  ColumnName { get; set; } = string.Empty;
    public override string ToString() =>
        TableAlias is not null ? $"{TableAlias}.{ColumnName}" : ColumnName;
}

/// <summary>Literal value: number, string, boolean, null.</summary>
public sealed class LiteralExpression : Expression
{
    public object? Value { get; set; }
    public override string ToString() => Value?.ToString() ?? "NULL";
}

/// <summary>Wildcard: <c>*</c> or <c>o.*</c></summary>
public sealed class WildcardExpression : Expression
{
    public string? TableAlias { get; set; }
    public override string ToString() =>
        TableAlias is not null ? $"{TableAlias}.*" : "*";
}

/// <summary>Aggregate function call: COUNT, SUM, AVG, MIN, MAX, DISTINCT_COUNT</summary>
public sealed class AggregateExpression : Expression
{
    public AggregateKind Kind     { get; set; }
    public Expression    Argument { get; set; } = default!;
    public override string ToString() => $"{Kind}({Argument})";
}

public enum AggregateKind { Count, Sum, Avg, Min, Max, DistinctCount }

/// <summary>Binary expression: <c>a > 100</c>, <c>a AND b</c></summary>
public sealed class BinaryExpression : Expression
{
    public Expression    Left     { get; set; } = default!;
    public BinaryOp      Operator { get; set; }
    public Expression    Right    { get; set; } = default!;
    public override string ToString() => $"({Left} {Operator} {Right})";
}

public enum BinaryOp
{
    Eq, Neq, Lt, Lte, Gt, Gte,
    And, Or,
    Add, Sub, Mul, Div, Mod,
    Like
}

/// <summary>Unary expression: NOT, negation</summary>
public sealed class UnaryExpression : Expression
{
    public UnaryOp    Operator { get; set; }
    public Expression Operand  { get; set; } = default!;
}

public enum UnaryOp { Not, Negate }

/// <summary>Generic function call (non-aggregate): UPPER, LOWER, CAST, etc.</summary>
public sealed class FunctionCallExpression : Expression
{
    public string           FunctionName { get; set; } = string.Empty;
    public List<Expression> Arguments    { get; set; } = new();
}

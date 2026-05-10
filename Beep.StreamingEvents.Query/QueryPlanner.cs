// ───────────────────────────────────────────────────────────────
//  Query Planner — converts AST → ExecutionPlan
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.QuerySyntax;
using SyntaxAggregateExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.AggregateExpression;
using SyntaxBinaryExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BinaryExpression;
using SyntaxExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.Expression;
using SyntaxSelectColumn = TheTechIdea.Beep.StreamandEvents.QuerySyntax.SelectColumn;
using SyntaxSelectStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.SelectStatement;
using SyntaxUnaryExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.UnaryExpression;
using SyntaxWildcardExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.WildcardExpression;
using SyntaxWindowKind = TheTechIdea.Beep.StreamandEvents.QuerySyntax.WindowKind;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

public sealed class QueryPlanner
{
    /// <summary>
    /// Build an <see cref="ExecutionPlan"/> from a parsed <see cref="SelectStatement"/>.
    /// The plan is a linear list of nodes in execution order (bottom → top).
    /// </summary>
    public ExecutionPlan Plan(SyntaxSelectStatement stmt)
    {
        var plan = new ExecutionPlan();

        // 1. Scan the source
        plan.Nodes.Add(new PlanNode
        {
            Kind        = PlanNodeKind.Scan,
            Description = $"Scan topic '{stmt.From.Source}'" +
                          (stmt.From.Alias is not null ? $" AS {stmt.From.Alias}" : ""),
            EstCost     = 1.0
        });

        // 2. Join (if present) — scan right side + merge
        if (stmt.Join is not null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Scan,
                Description = $"Scan join source '{stmt.Join.Source}'" +
                              (stmt.Join.Alias is not null ? $" AS {stmt.Join.Alias}" : "") +
                              (stmt.Join.Within.HasValue ? $" WITHIN {stmt.Join.Within.Value}" : ""),
                EstCost     = 1.0
            });

            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Join,
                Description = $"Stream-stream join ON {stmt.Join.Condition}",
                EstCost     = 5.0
            });
        }

        // 3. Filter — pushed down before aggregation (optimization)
        if (stmt.Where is not null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Filter,
                Description = $"Filter: {stmt.Where}",
                EstCost     = 0.5
            });
        }

        // 4. Window (if present)
        if (stmt.Window is not null)
        {
            string detail = stmt.Window.Kind switch
            {
                SyntaxWindowKind.Tumbling => $"TUMBLING SIZE {stmt.Window.Size}",
                SyntaxWindowKind.Hopping  => $"HOPPING SIZE {stmt.Window.Size} ADVANCE {stmt.Window.Advance}",
                SyntaxWindowKind.Sliding  => $"SLIDING SIZE {stmt.Window.Size}",
                SyntaxWindowKind.Session  => $"SESSION GAP {stmt.Window.Gap}",
                _ => stmt.Window.Kind.ToString()
            };
            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Window,
                Description = $"Window: {detail}",
                EstCost     = 3.0
            });
        }

        // 5. Aggregate
        bool hasAgg = HasAggregates(stmt);
        if (hasAgg || stmt.GroupBy.Count > 0)
        {
            var aggNames = CollectAggregateNames(stmt.Columns);
            string groupCols = stmt.GroupBy.Count > 0
                ? string.Join(", ", stmt.GroupBy.Select(e => e.ToString()))
                : "(none)";

            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Aggregate,
                Description = $"Aggregate: {string.Join(", ", aggNames)} GROUP BY {groupCols}",
                EstCost     = 4.0
            });
        }

        // 6. Projection — only if not SELECT *
        if (!stmt.Columns.Any(c => c.Expression is SyntaxWildcardExpression && ((SyntaxWildcardExpression)c.Expression).TableAlias is null))
        {
            var projCols = stmt.Columns.Select(c =>
                c.Alias ?? c.Expression.ToString() ?? "?").ToList();

            plan.Nodes.Add(new PlanNode
            {
                Kind        = PlanNodeKind.Project,
                Description = $"Project: {string.Join(", ", projCols)}",
                EstCost     = 0.2
            });
        }

        return plan;
    }

    // ─── Helpers ────────────────────────────────────────────────────────

    private static bool HasAggregates(SyntaxSelectStatement stmt) =>
        stmt.Columns.Any(c => ContainsAggregate(c.Expression));

    private static bool ContainsAggregate(SyntaxExpression expr) =>
        expr switch
        {
            SyntaxAggregateExpression => true,
            SyntaxBinaryExpression b  => ContainsAggregate(b.Left) || ContainsAggregate(b.Right),
            SyntaxUnaryExpression u   => ContainsAggregate(u.Operand),
            _ => false
        };

    private static List<string> CollectAggregateNames(List<SyntaxSelectColumn> cols)
    {
        var names = new List<string>();
        foreach (var col in cols)
            CollectAggregateNamesInner(col.Expression, names);
        return names;
    }

    private static void CollectAggregateNamesInner(SyntaxExpression expr, List<string> result)
    {
        switch (expr)
        {
            case SyntaxAggregateExpression a:
                result.Add(a.ToString());
                break;
            case SyntaxBinaryExpression b:
                CollectAggregateNamesInner(b.Left, result);
                CollectAggregateNamesInner(b.Right, result);
                break;
            case SyntaxUnaryExpression u:
                CollectAggregateNamesInner(u.Operand, result);
                break;
        }
    }
}

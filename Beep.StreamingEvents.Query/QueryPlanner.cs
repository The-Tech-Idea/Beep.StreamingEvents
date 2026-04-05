// ───────────────────────────────────────────────────────────────
//  Query Planner — converts AST → ExecutionPlan
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

public sealed class QueryPlanner
{
    /// <summary>
    /// Build an <see cref="ExecutionPlan"/> from a parsed <see cref="SelectStatement"/>.
    /// The plan is a linear list of nodes in execution order (bottom → top).
    /// </summary>
    public ExecutionPlan Plan(SelectStatement stmt)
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
                WindowKind.Tumbling => $"TUMBLING SIZE {stmt.Window.Size}",
                WindowKind.Hopping  => $"HOPPING SIZE {stmt.Window.Size} ADVANCE {stmt.Window.Advance}",
                WindowKind.Sliding  => $"SLIDING SIZE {stmt.Window.Size}",
                WindowKind.Session  => $"SESSION GAP {stmt.Window.Gap}",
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
        if (!stmt.Columns.Any(c => c.Expression is WildcardExpression && ((WildcardExpression)c.Expression).TableAlias is null))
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

    private static bool HasAggregates(SelectStatement stmt) =>
        stmt.Columns.Any(c => ContainsAggregate(c.Expression));

    private static bool ContainsAggregate(Expression expr) =>
        expr switch
        {
            AggregateExpression => true,
            BinaryExpression b  => ContainsAggregate(b.Left) || ContainsAggregate(b.Right),
            UnaryExpression u   => ContainsAggregate(u.Operand),
            _ => false
        };

    private static List<string> CollectAggregateNames(List<SelectColumn> cols)
    {
        var names = new List<string>();
        foreach (var col in cols)
            CollectAggregateNamesInner(col.Expression, names);
        return names;
    }

    private static void CollectAggregateNamesInner(Expression expr, List<string> result)
    {
        switch (expr)
        {
            case AggregateExpression a:
                result.Add(a.ToString());
                break;
            case BinaryExpression b:
                CollectAggregateNamesInner(b.Left, result);
                CollectAggregateNamesInner(b.Right, result);
                break;
            case UnaryExpression u:
                CollectAggregateNamesInner(u.Operand, result);
                break;
        }
    }
}

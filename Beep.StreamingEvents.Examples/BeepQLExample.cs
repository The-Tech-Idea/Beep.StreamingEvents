// ============================================================================
// Example: BeepQL Query Engine — Pull Queries, Push Queries, Explain
// ============================================================================
// Demonstrates the BeepQL SQL-like query language for streaming data.
// Covers lexing, parsing, pull queries, push (continuous) queries,
// creating streams and materialized views, and EXPLAIN plans.
//
// Key classes: QueryExecutor, BeepQLLexer, BeepQLParser, QueryPlanner,
//              QueryResult, QueryRow, ExecutionPlan
//
// Config file: beepql.properties
// ============================================================================

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.BeepQL;
using SyntaxParser = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BeepQLParser;
using SyntaxLexer = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BeepQLLexer;
using SyntaxSelectStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.SelectStatement;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class BeepQLExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== BeepQL Query Engine Example ===\n");

            // ── 1. Lexer — tokenize a query ───────────────────────────────────
            Console.WriteLine("--- Lexer ---");
            var sql = "SELECT orderId, total FROM orders WHERE total > 100 GROUP BY customerId";
            var lexer = new SyntaxLexer(sql);
            var tokens = lexer.Tokenize();

            Console.WriteLine($"  Query: {sql}");
            Console.WriteLine($"  Tokens: {tokens.Count}");
            foreach (var token in tokens.Take(8))
            {
                Console.WriteLine($"    {token.Kind,-20} '{token.Value}'  (pos {token.Pos})");
            }
            if (tokens.Count > 8)
                Console.WriteLine($"    ... and {tokens.Count - 8} more tokens\n");

            // ── 2. Parser — parse to AST ──────────────────────────────────────
            Console.WriteLine("--- Parser ---");
            var stmt = SyntaxParser.Parse(sql);
            Console.WriteLine($"  Statement type: {stmt.GetType().Name}");

            if (stmt is SyntaxSelectStatement select)
            {
                Console.WriteLine($"  Columns:  {select.Columns.Count}");
                Console.WriteLine($"  From:     {select.From.Source}");
                Console.WriteLine($"  HasWhere: {select.Where != null}");
                Console.WriteLine($"  GroupBy:  {select.GroupBy.Count} expressions\n");
            }

            // ── 3. Query Planner — generate execution plan ───────────────────
            Console.WriteLine("--- Query Planner ---");
            var planner = new QueryPlanner();
            if (stmt is SyntaxSelectStatement selectStmt)
            {
                var plan = planner.Plan(selectStmt);
                Console.WriteLine($"  Plan nodes: {plan.Nodes.Count}");
                foreach (var node in plan.Nodes)
                {
                    Console.WriteLine($"    [{node.Kind}] {node.Description} (est. cost: {node.EstCost:F1})");
                }
                Console.WriteLine();
            }

            // ── 4. EXPLAIN query ──────────────────────────────────────────────
            Console.WriteLine("--- EXPLAIN ---");
            await using var executor = new QueryExecutor();

            var explainPlan = executor.Explain(
                "SELECT customerId, COUNT(*) as order_count FROM orders GROUP BY customerId");
            Console.WriteLine("  EXPLAIN SELECT customerId, COUNT(*) ...");
            foreach (var node in explainPlan.Nodes)
            {
                Console.WriteLine($"    [{node.Kind}] {node.Description}");
            }
            Console.WriteLine();

            // ── 5. Pull query (one-shot) ──────────────────────────────────────
            Console.WriteLine("--- Pull Query ---");
            var pullResult = await executor.ExecuteAsync(
                "SELECT * FROM orders WHERE total > 50");

            Console.WriteLine($"  Mode:     {pullResult.Mode}");
            Console.WriteLine($"  Success:  {pullResult.IsSuccess}");
            Console.WriteLine($"  Columns:  {string.Join(", ", pullResult.ColumnNames)}");
            Console.WriteLine($"  Rows:     {pullResult.Rows.Count}");
            Console.WriteLine($"  Elapsed:  {pullResult.ElapsedMs}ms");
            if (pullResult.ErrorMessage != null)
                Console.WriteLine($"  Error:    {pullResult.ErrorMessage}");
            Console.WriteLine();

            // Print rows if any
            foreach (var row in pullResult.Rows.Take(5))
            {
                var values = string.Join(", ",
                    row.Values.Select(kv => $"{kv.Key}={kv.Value}"));
                Console.WriteLine($"    {values}");
            }
            Console.WriteLine();

            // ── 6. Push query (continuous) ────────────────────────────────────
            Console.WriteLine("--- Push Query (3s window) ---");
            using var pushCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));

            try
            {
                var count = 0;
                await foreach (var row in executor.ExecutePushQueryAsync(
                    "SELECT orderId, total FROM orders EMIT CHANGES",
                    pushCts.Token))
                {
                    count++;
                    var vals = string.Join(", ",
                        row.Values.Select(kv => $"{kv.Key}={kv.Value}"));
                    Console.WriteLine($"  [Push] Row {count}: {vals}");
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("  Push query cancelled after 3s\n");
            }

            // ── 7. Parse advanced queries ─────────────────────────────────────
            Console.WriteLine("--- Advanced Query Parsing ---");

            // Windowed aggregation
            var windowedSql = "SELECT customerId, SUM(total) as revenue " +
                              "FROM orders WINDOW TUMBLING(SIZE 5 MINUTES) " +
                              "GROUP BY customerId";
            var windowedStmt = SyntaxParser.Parse(windowedSql);
            Console.WriteLine($"  Windowed query: {windowedStmt.GetType().Name}");

            // Join query
            var joinSql = "SELECT o.orderId, c.name " +
                          "FROM orders o JOIN customers c ON o.customerId = c.id " +
                          "WITHIN 10 MINUTES";
            var joinStmt = SyntaxParser.Parse(joinSql);
            Console.WriteLine($"  Join query: {joinStmt.GetType().Name}");

            // Create stream
            var createSql = "CREATE STREAM high_value_orders AS " +
                            "SELECT * FROM orders WHERE total > 1000";
            var createStmt = SyntaxParser.Parse(createSql);
            Console.WriteLine($"  Create stream: {createStmt.GetType().Name}");

            // Create materialized view
            var mvSql = "CREATE MATERIALIZED VIEW order_counts AS " +
                        "SELECT customerId, COUNT(*) as cnt FROM orders GROUP BY customerId";
            var mvStmt = SyntaxParser.Parse(mvSql);
            Console.WriteLine($"  Materialized view: {mvStmt.GetType().Name}");

            // Drop
            var dropSql = "DROP STREAM high_value_orders";
            var dropStmt = SyntaxParser.Parse(dropSql);
            Console.WriteLine($"  Drop: {dropStmt.GetType().Name}\n");

            Console.WriteLine("=== BeepQL Query Engine Example Complete ===");
        }
    }
}

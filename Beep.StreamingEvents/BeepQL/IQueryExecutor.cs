using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

/// <summary>
/// Abstraction for the BeepQL query engine — lets the admin service execute
/// queries without a direct dependency on the parser/planner/executor assembly.
/// </summary>
public interface IQueryExecutor : IAsyncDisposable
{
    /// <summary>Parse and execute a BeepQL string.</summary>
    Task<QueryResult> ExecuteAsync(string ql, CancellationToken ct = default);

    /// <summary>Return the execution plan without running the query.</summary>
    ExecutionPlan Explain(string ql);

    /// <summary>List all active continuous queries.</summary>
    IReadOnlyList<ContinuousQueryInfo> ListContinuousQueries();

    /// <summary>Register a materialized view by name so it can be queried.</summary>
    void RegisterView(string name, IMaterializedViewAdapter view);

    /// <summary>Unregister a materialized view.</summary>
    bool UnregisterView(string name);
}

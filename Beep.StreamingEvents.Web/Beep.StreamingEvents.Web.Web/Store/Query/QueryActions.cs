using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.Query;

// ── Execute / Explain ─────────────────────────────────────────────────────────
public sealed record ExecuteQueryAction(string Ql);
public sealed record ExecuteQuerySuccessAction(QueryResultDto Result);
public sealed record ExecuteQueryFailedAction(string Error);

public sealed record ExplainQueryAction(string Ql);
public sealed record ExplainQuerySuccessAction(ExecutionPlanDto Plan);
public sealed record ExplainQueryFailedAction(string Error);

// ── Continuous Queries ────────────────────────────────────────────────────────
public sealed record LoadContinuousQueriesAction;
public sealed record LoadContinuousQueriesSuccessAction(IReadOnlyList<ContinuousQueryDto> Items);
public sealed record LoadContinuousQueriesFailedAction(string Error);

public sealed record DropContinuousQueryAction(string QueryId);
public sealed record DropContinuousQuerySuccessAction(string QueryId);
public sealed record DropContinuousQueryFailedAction(string Error);

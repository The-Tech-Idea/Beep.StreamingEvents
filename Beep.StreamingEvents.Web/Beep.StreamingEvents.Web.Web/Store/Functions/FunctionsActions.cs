using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.Functions;

public sealed record LoadFunctionsAction;
public sealed record LoadFunctionsSuccessAction(IReadOnlyList<FunctionSummaryDto> Items);
public sealed record LoadFunctionsFailedAction(string Error);

public sealed record LoadFunctionDetailAction(string Name);
public sealed record LoadFunctionDetailSuccessAction(FunctionDetailDto Detail);
public sealed record LoadFunctionDetailFailedAction(string Error);

public sealed record DeployFunctionAction(DeployFunctionViewModel Vm);
public sealed record DeployFunctionSuccessAction(FunctionDetailDto Detail);
public sealed record DeployFunctionFailedAction(string Error);

public sealed record StartFunctionAction(string Name);
public sealed record StartFunctionSuccessAction;
public sealed record StartFunctionFailedAction(string Error);

public sealed record StopFunctionAction(string Name);
public sealed record StopFunctionSuccessAction;
public sealed record StopFunctionFailedAction(string Error);

public sealed record PauseFunctionAction(string Name);
public sealed record PauseFunctionSuccessAction;
public sealed record PauseFunctionFailedAction(string Error);

public sealed record ResumeFunctionAction(string Name);
public sealed record ResumeFunctionSuccessAction;
public sealed record ResumeFunctionFailedAction(string Error);

public sealed record DeleteFunctionAction(string Name);
public sealed record DeleteFunctionSuccessAction(string Name);
public sealed record DeleteFunctionFailedAction(string Error);

using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.Connectors;

public sealed record LoadConnectorsAction;
public sealed record LoadConnectorsSuccessAction(IReadOnlyList<ConnectorSummaryDto> Items);
public sealed record LoadConnectorsFailedAction(string Error);

public sealed record LoadConnectorDetailAction(string Name);
public sealed record LoadConnectorDetailSuccessAction(ConnectorDetailDto Connector);
public sealed record LoadConnectorDetailFailedAction(string Error);

public sealed record CreateConnectorAction(CreateConnectorViewModel Vm);
public sealed record CreateConnectorSuccessAction(ConnectorDetailDto Connector);
public sealed record CreateConnectorFailedAction(string Error);

public sealed record DeleteConnectorAction(string Name);
public sealed record DeleteConnectorSuccessAction(string Name);
public sealed record DeleteConnectorFailedAction(string Error);

public sealed record PauseConnectorAction(string Name);
public sealed record PauseConnectorSuccessAction(string Name);
public sealed record ResumeConnectorAction(string Name);
public sealed record ResumeConnectorSuccessAction(string Name);
public sealed record RestartConnectorAction(string Name);
public sealed record RestartConnectorSuccessAction(string Name);
public sealed record ConnectorActionFailedAction(string Error);

public sealed record LoadConnectorTypesAction;
public sealed record LoadConnectorTypesSuccessAction(IReadOnlyList<ConnectorTypeDto> Types);
public sealed record LoadConnectorTypesFailedAction(string Error);

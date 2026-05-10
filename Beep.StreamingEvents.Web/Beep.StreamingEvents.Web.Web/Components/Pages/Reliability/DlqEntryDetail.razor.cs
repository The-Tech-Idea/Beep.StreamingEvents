using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public partial class DlqEntryDetail : ComponentBase
{
    [Parameter] public DlqEntryDto? Entry { get; set; }
}
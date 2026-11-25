using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wolverine;

namespace App.Api.Controllers;

// Application-Schicht:
//   public record Create[Name](string Name);
//   public record [Name]Created(Guid Id);
//   public record [Name]AlreadyExists(string Name);
//   public union Create[Name]Result([Name]Created, [Name]AlreadyExists);
//
// Cookie-Session: Zustandsändernde Endpoints brauchen Antiforgery-Schutz.
[Authorize]
[ApiController]
[Route("api/[controller]")]
public class [Name]Controller(IMessageBus bus) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(Create[Name] command, CancellationToken cancellationToken)
    {
        var result = await bus.InvokeAsync<Create[Name]Result>(command, cancellationToken);

        // Kein "_"-Zweig: neue Union-Fälle sollen eine Compiler-Warnung auslösen.
        return result switch
        {
            [Name]Created created => Created($"/api/[resource]/{created.Id}", created),
            [Name]AlreadyExists => Conflict(),
        };
    }
}

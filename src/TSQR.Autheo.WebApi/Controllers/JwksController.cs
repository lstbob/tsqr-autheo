using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.WebApi.Controllers;

[ApiController]
[AllowAnonymous]
public sealed class JwksController(IJwksService jwks) : ControllerBase
{
    [HttpGet("/.well-known/jwks.json")]
    [ProducesResponseType(typeof(JwksDocument), StatusCodes.Status200OK)]
    public IActionResult Get() => Ok(new JwksDocument(jwks.GetKeys()));
}

public sealed record JwksDocument(
    [property: JsonPropertyName("keys")] IReadOnlyList<JwksKey> Keys);

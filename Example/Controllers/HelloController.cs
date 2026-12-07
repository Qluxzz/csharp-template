using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Example.Controllers;

[ApiController]
public class HelloController : ControllerBase
{
    /// <summary>
    /// The reference endpoint shape: a controller action that returns a declared typed result.
    /// </summary>
    [HttpGet("/")]
    public Ok<string> Get() => TypedResults.Ok("Hello, World!");
}

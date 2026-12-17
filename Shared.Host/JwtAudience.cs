using RefinedStrings;

namespace Shared.Host;

/// <summary>
/// The <c>aud</c> claim a bearer token must carry to be accepted, e.g. <c>https://api.example.com</c>.
/// </summary>
[RefinedString(Rule = typeof(StringOrUri))]
public sealed partial record JwtAudience;

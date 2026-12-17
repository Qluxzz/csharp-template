using RefinedStrings;

namespace Shared.Host;

/// <summary>
/// The <c>iss</c> claim a bearer token must carry to be accepted, e.g. <c>https://example.eu.auth0.com/</c>.
/// </summary>
[RefinedString(Rule = typeof(StringOrUri))]
public sealed partial record JwtIssuer;

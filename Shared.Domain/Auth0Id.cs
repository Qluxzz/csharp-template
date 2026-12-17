using RefinedStrings;

namespace Shared.Domain;

/// <summary>
/// An Auth0 user id, e.g. <c>auth0|507f1f77bcf86cd799439011</c>. Holding one means it has
/// already been parsed, so code receiving it never has to check the format again.
/// </summary>
[RefinedString(Pattern = @"^auth0\|[0-9a-f]{24}$", Example = "auth0|507f1f77bcf86cd799439011")]
public sealed partial record Auth0Id;

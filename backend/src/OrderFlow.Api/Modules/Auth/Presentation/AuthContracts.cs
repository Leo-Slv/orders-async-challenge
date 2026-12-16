using System.Text.Json;

namespace OrderFlow.Api.Modules.Auth.Presentation;

/// <summary>Raw JSON so that every invalid field is reported, as in the orders.</summary>
public sealed record RegisterRequest(JsonElement Name, JsonElement Email, JsonElement Password);

/// <summary>Raw JSON so that every invalid field is reported, as in the orders.</summary>
public sealed record LoginRequest(JsonElement Email, JsonElement Password);

/// <param name="AccessToken">For the Authorization header, or for the query string of the hub.</param>
/// <param name="ExpiresIn">In seconds, from now.</param>
/// <param name="User">Who is in.</param>
public sealed record SessionResponse(string AccessToken, int ExpiresIn, UserResponse User);

public sealed record UserResponse(string Name);

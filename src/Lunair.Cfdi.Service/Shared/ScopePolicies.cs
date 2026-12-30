using Microsoft.AspNetCore.Authorization;

namespace Lunair.Cfdi.Service.Shared;

public static class ScopePolicies
{
    /// <summary>Adds a policy, with the name of the scope, that only accepts tokens with that scope.</summary>
    public static AuthorizationBuilder AddScopePolicy(this AuthorizationBuilder builder, string scope) =>
        // The token lists its scopes in one claim, separated by spaces.
        builder.AddPolicy(scope, policy => policy.RequireAssertion(context =>
            context.User.FindFirst("scope")?.Value.Split(' ').Contains(scope) is true));
}

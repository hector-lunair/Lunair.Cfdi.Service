using Microsoft.AspNetCore.Authorization;

namespace Lunair.Cfdi.Service.Shared;

public static class ScopePolicies
{
    /// <summary>Adds a policy for each scope, with its name, that only accepts tokens with that scope.</summary>
    public static AuthorizationBuilder AddScopePolicies(this AuthorizationBuilder builder)
    {
        foreach (var scope in Scopes.All)
        {
            // The token lists its scopes in one claim, separated by spaces.
            builder.AddPolicy(scope, policy => policy.RequireAssertion(context =>
                context.User.FindFirst("scope")?.Value.Split(' ').Contains(scope) is true));
        }

        return builder;
    }
}

using MedicalCenter.Application.Abstractions;

namespace MedicalCenter.Api.Security;

/// <summary>
/// Lets trusted background work (the eligibility worker) run a DI scope as <see cref="SystemCurrentUser"/>, while every
/// request scope resolves <see cref="HttpCurrentUser"/>. The only way in is <see cref="CreateSystemScope"/>: nothing a
/// client sends can set it, and it refuses to run while an HTTP request is in flight on the calling flow.
/// </summary>
internal static class SystemIdentity
{
    /// <summary>
    /// <c>ICurrentUser</c> resolves per scope: the system user if <see cref="CreateSystemScope"/> marked the scope,
    /// otherwise the caller from the JWT.
    /// </summary>
    public static IServiceCollection AddCurrentUser(this IServiceCollection services)
    {
        services.AddScoped<SystemScopeMarker>();
        services.AddScoped<HttpCurrentUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<SystemScopeMarker>().IsSystem
            ? new SystemCurrentUser()
            : sp.GetRequiredService<HttpCurrentUser>());
        return services;
    }

    /// <summary>A new scope whose <c>ICurrentUser</c> is the system user (all locations, RLS role <c>System</c>).</summary>
    public static AsyncServiceScope CreateSystemScope(this IServiceProvider services)
    {
        if (services.GetService<IHttpContextAccessor>()?.HttpContext is not null)
        {
            throw new InvalidOperationException("A system scope cannot be created while handling an HTTP request.");
        }

        var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<SystemScopeMarker>().MarkSystem();
        return scope;
    }

    /// <summary>Per-scope flag. Sealed and internal: only <see cref="CreateSystemScope"/> sets it, before anything resolves.</summary>
    internal sealed class SystemScopeMarker
    {
        private bool resolved;

        public bool IsSystem
        {
            get
            {
                resolved = true;
                return field;
            }
            private set;
        }

        public void MarkSystem()
        {
            // Once ICurrentUser was resolved in this scope (and maybe a DbContext built with it), flipping the flag
            // would leave two identities in one scope.
            if (resolved)
            {
                throw new InvalidOperationException("The scope's identity was already resolved.");
            }

            IsSystem = true;
        }
    }
}

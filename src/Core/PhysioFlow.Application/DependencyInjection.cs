using Microsoft.Extensions.DependencyInjection;

namespace PhysioFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Application-layer stateless services/validators are registered here.
        return services;
    }
}

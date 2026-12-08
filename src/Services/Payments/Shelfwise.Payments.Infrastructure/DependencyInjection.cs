using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Infrastructure.Acl;

namespace Shelfwise.Payments.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration["PaymentGateway:BaseUrl"]
            ?? throw new InvalidOperationException("Configuration 'PaymentGateway:BaseUrl' is missing.");

        services.AddSingleton<PaymentGatewayTranslator>();
        services.AddHttpClient<PaymentGatewayAdapter>(client => client.BaseAddress = new Uri(baseUrl));
        services.AddScoped<IPaymentGatewayPort, PaymentGatewayAcl>();

        return services;
    }
}

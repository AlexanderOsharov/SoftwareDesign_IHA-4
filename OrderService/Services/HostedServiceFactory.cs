using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace OrderService.Services;

public static class HostedServiceFactory
{
    public static IHostedService CreateOutboxPublisher(IServiceProvider sp) =>
        ActivatorUtilities.CreateInstance<OutboxPublisher>(sp);

    public static IHostedService CreateKafkaOrderConsumer(IServiceProvider sp) =>
        ActivatorUtilities.CreateInstance<KafkaOrderConsumer>(sp);
}
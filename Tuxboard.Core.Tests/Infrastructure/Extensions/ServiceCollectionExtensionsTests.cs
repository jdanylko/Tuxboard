using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Infrastructure;
using Tuxboard.Core.Infrastructure.Services;
using System.Reflection;
using System.Linq;

namespace Tuxboard.Core.Tests.Infrastructure.Extensions;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddTuxboardDashboard_WithValidConfiguration_AddsServices()
    {
        // Arrange
        const string connectionString = "Server=MyServer;Database=Tuxboard;Trusted_Connection=True;MultipleActiveResultSets=true";
        const string schema = "MySchema";
        var jsonConfig = $$$"""
                            {
                                "TuxboardConfig": {
                                    "ConnectionString": "{{{connectionString}}}",
                                    "Schema": "{{{schema}}}"
                                }
                            }
                            """;

        // Load the JSON string into a stream
        using MemoryStream stream = new();
        using StreamWriter writer = new(stream);
        writer.Write(jsonConfig);
        writer.Flush();
        stream.Position = 0;

        // Add the JSON stream to the configuration builder
        IConfiguration configuration = new ConfigurationBuilder().AddJsonStream(stream).Build();
        ServiceCollection services = new();

        // Act
        services.AddTuxboardDashboard<int>(configuration);
        var provider = services.BuildServiceProvider();
        var config = provider.GetService<ITuxboardConfig>();

        // Assert
        Assert.NotNull(config);
        Assert.Equal(connectionString, config.ConnectionString);
        Assert.Equal(schema, config.Schema);
        Assert.Contains(services, d => d.ServiceType == typeof(IDashboardService<int>));
        Assert.Contains(services, d => d.ServiceType == typeof(ITuxDbContext<int>));
    }

    [Fact]
    public void AddTuxboardDashboard_WithNullConfiguration_ThrowsArgumentNullException()
    {
        // Arrange
        var services = new ServiceCollection();
        var method = typeof(ServiceCollectionExtensions).GetMethods().First(m => m.Name == "AddTuxboardDashboard" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(IConfiguration)).MakeGenericMethod(typeof(int));
        object? nullArg = null;
        object?[] args = [services, nullArg];

        // Act & Assert
        var ex = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, args));
        Assert.IsType<ArgumentNullException>(ex.InnerException);
    }

    [Fact]
    public void AddTuxboardDashboard_WithSetupConfig_AddsServices()
    {
        // Arrange
        const string connectionString = "SomeConnection";
        const string schema = "some-schema";
        Action<TuxboardConfig> setupConfig = config =>
        {
            config.ConnectionString = connectionString;
            config.Schema = schema;
        };
        ServiceCollection services = new();
        // Act
        services.AddTuxboardDashboard<int>(setupConfig);
        var provider = services.BuildServiceProvider();
        var config = provider.GetService<ITuxboardConfig>();

        // Assert
        Assert.NotNull(config);
        Assert.Equal(connectionString, config.ConnectionString);
        Assert.Equal(schema, config.Schema);
        Assert.Contains(services, d => d.ServiceType == typeof(IDashboardService<int>));
        Assert.Contains(services, d => d.ServiceType == typeof(ITuxDbContext<int>));
    }

    [Fact]
    public void AddTuxboardDashboard_WithNullSetupConfig_ThrowsArgumentNullException()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act & Assert
        var method = typeof(ServiceCollectionExtensions).GetMethods().First(m => m.Name == "AddTuxboardDashboard" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Action<TuxboardConfig>)).MakeGenericMethod(typeof(int));
        object? nullArg = null;
        object?[] args = [services, nullArg];
        var ex = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, args));
        Assert.IsType<ArgumentNullException>(ex.InnerException);
    }

    // -------------------------------------------------------------------------
    // DATA-007: ITuxDbContext<T> is the request's scoped TuxDbContext<T>, not a new one per resolve
    // -------------------------------------------------------------------------

    private const string CustomSchema = "custom";

    public static TheoryData<string> Overloads => new() { "configuration", "setupConfig" };

    private static ServiceProvider BuildProvider(string overload)
    {
        ServiceCollection services = new();
        if (overload == "configuration")
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TuxboardConfig:ConnectionString"] = "Server=.;Database=Tuxboard;Trusted_Connection=True",
                    ["TuxboardConfig:Schema"] = CustomSchema
                })
                .Build();
            services.AddTuxboardDashboard<int>(configuration);
        }
        else
        {
            services.AddTuxboardDashboard<int>(c =>
            {
                c.ConnectionString = "Server=.;Database=Tuxboard;Trusted_Connection=True";
                c.Schema = CustomSchema;
            });
        }
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Theory]
    [MemberData(nameof(Overloads))]
    public void AddTuxboardDashboard_InOneScope_InterfaceAndContextAreTheSameInstance(string overload)
    {
        using var provider = BuildProvider(overload);
        using var scope = provider.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<ITuxDbContext<int>>();
        var second = scope.ServiceProvider.GetRequiredService<ITuxDbContext<int>>();
        var concrete = scope.ServiceProvider.GetRequiredService<TuxDbContext<int>>();

        Assert.Same(first, second);
        Assert.Same(concrete, first);
    }

    [Theory]
    [MemberData(nameof(Overloads))]
    public void AddTuxboardDashboard_InDifferentScopes_ContextsDiffer(string overload)
    {
        using var provider = BuildProvider(overload);
        using var scope1 = provider.CreateScope();
        using var scope2 = provider.CreateScope();

        Assert.NotSame(
            scope1.ServiceProvider.GetRequiredService<ITuxDbContext<int>>(),
            scope2.ServiceProvider.GetRequiredService<ITuxDbContext<int>>());
    }

    /// <summary>
    /// The context reads its schema from IOptions&lt;TuxboardConfig&gt;. The registration must supply the
    /// configured values: before, the context either could not be built or silently used the defaults (dbo).
    /// </summary>
    [Theory]
    [MemberData(nameof(Overloads))]
    public void AddTuxboardDashboard_ContextUsesTheConfiguredSchema(string overload)
    {
        using var provider = BuildProvider(overload);
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<TuxDbContext<int>>();

        Assert.Equal(CustomSchema, context.Model.GetDefaultSchema());
    }
}

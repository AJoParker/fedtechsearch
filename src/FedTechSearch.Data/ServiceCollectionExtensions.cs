using FedTechSearch.Core.Enrichment;
using FedTechSearch.Core.Taxonomy;
using FedTechSearch.Data.Alerts;
using FedTechSearch.Data.Email;
using FedTechSearch.Data.Feedback;
using FedTechSearch.Data.Ingest;
using FedTechSearch.Data.Llm;
using FedTechSearch.Data.Search;
using FedTechSearch.Data.Seo;
using FedTechSearch.Data.Stats;
using FedTechSearch.Data.UsaJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace FedTechSearch.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>Database, taxonomy and search. Used by the API.</summary>
    public static IServiceCollection AddFedTechSearch(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = ConnectionString(config);
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));

        var taxonomyPath = config["TaxonomyPath"];
        services.AddSingleton(_ => string.IsNullOrWhiteSpace(taxonomyPath)
            ? CompiledTaxonomy.LoadEmbedded()
            : CompiledTaxonomy.FromFile(taxonomyPath));

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<JobSearch>();
        services.AddScoped<StatsQuery>();

        // Server-rendered job pages, sitemap and robots.txt (the API serves them; nginx routes them).
        services.Configure<SeoOptions>(config.GetSection(SeoOptions.Section));
        services.AddHttpClient(AppShell.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<AppShell>();
        services.AddSingleton<JobPageRenderer>();

        // Email alerts: the API handles sign-up and management; the ingest worker sends digests.
        services.Configure<AlertOptions>(config.GetSection(AlertOptions.Section));
        services.Configure<AppOptions>(config.GetSection(AppOptions.Section));
        services.Configure<EmailOptions>(config.GetSection(EmailOptions.Section));
        if (string.Equals(config[$"{EmailOptions.Section}:Provider"], "Ses", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IEmailSender, SesEmailSender>();
        else
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<AlertTokens>();
        services.AddScoped<AlertService>();

        services.Configure<FeedbackOptions>(config.GetSection(FeedbackOptions.Section));
        services.AddSingleton<FeedbackKey>();
        services.AddScoped<FeedbackService>();
        return services;
    }

    /// <summary>
    /// ConnectionStrings:Jobs, with Database:Password merged in when it is set. On AWS the password
    /// comes from Secrets Manager as its own value, and the rest of the string is plain config.
    /// </summary>
    public static string ConnectionString(IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Jobs")
                               ?? throw new InvalidOperationException("ConnectionStrings:Jobs is not set.");
        var password = config["Database:Password"];
        if (string.IsNullOrEmpty(password)) return connectionString;
        return new NpgsqlConnectionStringBuilder(connectionString) { Password = password }.ConnectionString;
    }

    /// <summary>Everything above plus the USAJOBS client, enrichment and ingest. Used by the worker.</summary>
    public static IServiceCollection AddFedTechIngest(this IServiceCollection services, IConfiguration config)
    {
        services.AddFedTechSearch(config);

        services.Configure<UsaJobsOptions>(config.GetSection(UsaJobsOptions.Section));
        services.Configure<LlmOptions>(config.GetSection(LlmOptions.Section));
        services.Configure<RuleExtractorOptions>(config.GetSection("Rules"));

        services.AddHttpClient<UsaJobsClient>(c => c.Timeout = TimeSpan.FromMinutes(2));
        services.AddHttpClient<OpenAiCompatibleClassifier>();

        services.AddSingleton(sp => new RuleExtractor(
            sp.GetRequiredService<CompiledTaxonomy>(),
            sp.GetRequiredService<IOptions<RuleExtractorOptions>>().Value));

        services.AddScoped<ILlmClassifier>(sp =>
            sp.GetRequiredService<IOptions<LlmOptions>>().Value.Mode == LlmMode.Off
                ? (ILlmClassifier)new NullLlmClassifier()
                : sp.GetRequiredService<OpenAiCompatibleClassifier>());

        services.AddScoped(sp => new JobEnricher(
            sp.GetRequiredService<CompiledTaxonomy>(),
            sp.GetRequiredService<RuleExtractor>(),
            sp.GetRequiredService<ILlmClassifier>(),
            sp.GetRequiredService<IOptions<LlmOptions>>().Value.Mode));

        services.AddScoped<StatsSnapshotService>();
        services.AddScoped<IngestService>();
        services.AddScoped<AlertDigestService>();
        return services;
    }
}

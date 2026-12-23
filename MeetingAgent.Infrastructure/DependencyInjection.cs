using MeetingAgent.Application.AI;
using MeetingAgent.Application.Abstractions;
using MeetingAgent.Application.Calendar;
using MeetingAgent.Application.Messaging;
using MeetingAgent.Application.Notifications;
using MeetingAgent.Application.Users;
using MeetingAgent.Domain.Conversations;
using MeetingAgent.Domain.Repositories;
using MeetingAgent.Infrastructure.AI;
using MeetingAgent.Infrastructure.Auditing;
using MeetingAgent.Infrastructure.Calendar;
using MeetingAgent.Infrastructure.Identity;
using MeetingAgent.Infrastructure.Meetings;
using MeetingAgent.Infrastructure.Messaging;
using MeetingAgent.Infrastructure.Messaging.Email;
using MeetingAgent.Infrastructure.Messaging.WhatsApp;
using MeetingAgent.Infrastructure.Notifications;
using MeetingAgent.Infrastructure.Persistence;
using MeetingAgent.Infrastructure.Scheduling;
using MeetingAgent.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI;

namespace MeetingAgent.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool allowUnsignedWebhooks = false)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Configuração obrigatória ausente: ConnectionStrings:Default.");

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.EnableRetryOnFailure()));

        services
            .AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddClaimsPrincipalFactory<AdditionalUserClaimsPrincipalFactory>()
            .AddDefaultTokenProviders();

        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IMeetingRepository, MeetingRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IUserAdminService, UserAdminService>();

        AddCalendar(services, configuration);
        AddAi(services, configuration);
        AddMessaging(services, configuration, allowUnsignedWebhooks);

        services.AddHostedService<MeetingSchedulerHostedService>();

        return services;
    }

    private static void AddMessaging(IServiceCollection services, IConfiguration configuration, bool allowUnsignedWebhooks)
    {
        AddWahaChannel(services, configuration);
        services.AddSingleton<IWebhookSignatureValidator>(provider => new WahaWebhookSignatureValidator(
            provider.GetRequiredService<IOptions<WahaOptions>>(),
            allowUnsignedWebhooks));
        AddEmailChannel(services, configuration);

        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddScoped<INotificationService, NotificationService>();
    }

    private static void AddWahaChannel(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(WahaOptions.SectionName);
        services.Configure<WahaOptions>(section);

        var options = section.Get<WahaOptions>();
        if (options?.IsConfigured == true)
        {
            services.AddHttpClient<WahaMessageChannel>();
            services.AddScoped<IMessageChannel>(provider => provider.GetRequiredService<WahaMessageChannel>());
            services.AddHttpClient<WahaMediaDownloader>();
            services.AddScoped<IWhatsAppMediaDownloader>(provider => provider.GetRequiredService<WahaMediaDownloader>());
            return;
        }

        services.AddScoped<IMessageChannel>(provider => new LogOnlyMessageChannel(
            MessageChannel.WhatsApp,
            provider.GetRequiredService<ILogger<LogOnlyMessageChannel>>()));
        services.AddScoped<IWhatsAppMediaDownloader, NullWhatsAppMediaDownloader>();
    }

    private static void AddEmailChannel(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SmtpOptions.SectionName);
        services.Configure<SmtpOptions>(section);

        var options = section.Get<SmtpOptions>();
        if (options?.IsConfigured == true)
        {
            services.AddScoped<IMessageChannel, SmtpEmailMessageChannel>();
            return;
        }

        services.AddScoped<IMessageChannel>(provider => new LogOnlyMessageChannel(
            MessageChannel.Email,
            provider.GetRequiredService<ILogger<LogOnlyMessageChannel>>()));
    }

    private static void AddAi(IServiceCollection services, IConfiguration configuration)
    {
        var openAiSection = configuration.GetSection(OpenAiOptions.SectionName);
        services.Configure<OpenAiOptions>(openAiSection);

        services.AddScoped<IRecipientInferenceService, RecipientInferenceService>();

        var openAiOptions = openAiSection.Get<OpenAiOptions>();
        if (openAiOptions?.IsConfigured != true)
        {
            services.AddScoped<IMessageGenerator, TemplateMessageGenerator>();
            services.AddScoped<IIntentClassifier, KeywordIntentClassifier>();
            services.AddScoped<IMeetingContextExtractor, MeetingContextExtractor>();
            services.AddScoped<IMeetingQuestionResponder, KeywordMeetingQuestionResponder>();
            services.AddScoped<ISpeechToTextService, NullSpeechToTextService>();
            return;
        }

        var openAiClient = new OpenAIClient(openAiOptions.ApiKey);

        services.AddChatClient(openAiClient.GetChatClient(openAiOptions.Model).AsIChatClient());
        services.AddScoped<IMessageGenerator, OpenAiMessageGenerator>();
        services.AddScoped<IIntentClassifier, OpenAiIntentClassifier>();
        services.AddScoped<IMeetingContextExtractor, OpenAiMeetingContextExtractor>();
        services.AddScoped<IMeetingQuestionResponder, OpenAiMeetingQuestionResponder>();

        services.AddSingleton(openAiClient.GetAudioClient(openAiOptions.TranscriptionModel));
        services.AddScoped<ISpeechToTextService, OpenAiSpeechToTextService>();
    }

    private static void AddCalendar(IServiceCollection services, IConfiguration configuration)
    {
        var googleSection = configuration.GetSection(GoogleCalendarOptions.SectionName);
        services.Configure<GoogleCalendarOptions>(googleSection);

        services.AddScoped<IImplanterDirectory, ImplanterDirectory>();

        var googleOptions = googleSection.Get<GoogleCalendarOptions>();
        if (googleOptions?.IsConfigured == true)
            services.AddScoped<ICalendarProvider, GoogleCalendarProvider>();
        else
            services.AddScoped<ICalendarProvider, NullCalendarProvider>();
    }
}

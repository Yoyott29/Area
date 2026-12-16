using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Gmail;

/// <param name="AccessToken">GMAIL_ACCESS_TOKEN, or null when it is not set.</param>
/// <param name="Account">The mailbox in the URL, "me" for the token's own account.</param>
public sealed record GmailOptions(string? AccessToken, string Account);

public static class GmailConnector
{
    public const string HttpClientName = "gmail";

    public static IServiceCollection AddGmailConnector(this IServiceCollection services, IConfiguration configuration)
    {
        var token = configuration["GMAIL_ACCESS_TOKEN"]?.Trim();
        var account = configuration["GMAIL_ACCOUNT"]?.Trim();
        services.AddSingleton(new GmailOptions(
            string.IsNullOrEmpty(token) ? null : token,
            string.IsNullOrEmpty(account) ? "me" : account));
        services.AddHttpClient(HttpClientName);

        services.AddService(new ServiceInfo("gmail", "Gmail", AuthKind.OAuth2)
        {
            Category = ServiceCategories.Communication,
            Color = "#EA4335",
            Icon = "gmail",
            Description = "Messagerie Google : réagissez aux nouveaux e-mails et envoyez des messages. Cette connexion sert aussi à Agenda, Sheets, Drive et Tasks.",
        });
        services.AddNode<NewMessageTrigger>();
        services.AddNode<SendEmailReaction>();
        return services;
    }
}

using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Productivity;

public static class ProductivityConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "productivity";

    public static IServiceCollection AddProductivityConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));

        // Google family: one Google grant, stored under the "gmail" service.
        Google(services, "google_calendar", "Google Agenda", "googlecalendar", "#4285F4", "Agenda Google : réagissez aux événements à venir et créez-en de nouveaux.");
        services.AddNode<EventStartingSoonTrigger>();
        services.AddNode<NewCalendarEventTrigger>();
        services.AddNode<CreateCalendarEventReaction>();

        Google(services, "google_sheets", "Google Sheets", "googlesheets", "#34A853", "Tableur Google : ajoutez des lignes et réagissez aux nouvelles lignes.");
        services.AddNode<AppendRowReaction>();
        services.AddNode<NewRowTrigger>();

        Google(services, "google_drive", "Google Drive", "googledrive", "#4285F4", "Stockage Google : créez des fichiers texte et réagissez aux nouveaux fichiers.");
        services.AddNode<NewFileTrigger>();
        services.AddNode<CreateTextFileReaction>();

        Google(services, "google_tasks", "Google Tasks", "googletasks", "#4285F4", "Liste de tâches Google : créez des tâches et réagissez à leur achèvement.");
        services.AddNode<CreateGoogleTaskReaction>();
        services.AddNode<TaskCompletedTrigger>();

        Key(services, "trello", "Trello", "trello", "#0052CC", "Tableaux Kanban : créez des cartes et réagissez aux nouvelles cartes.",
            "Créez un Power-Up Trello pour obtenir une clé API, puis générez un token depuis le lien « Token » de cette page, et collez les deux ici.",
            "https://trello.com/power-ups/admin",
            new CredentialField("api_key", "Clé API", true, "Clé de votre Power-Up"), new CredentialField("token", "Token", true, "Token généré"));
        services.AddNode<CreateCardReaction>();
        services.AddNode<NewCardTrigger>();

        Key(services, "notion", "Notion", "notion", "#000000", "Espace de travail et bases de données : créez des pages et réagissez aux nouvelles pages.",
            "Créez une intégration interne, copiez son secret, puis partagez votre base de données avec elle (menu « ... » > Connexions).",
            "https://www.notion.so/profile/integrations",
            new CredentialField("token", "Internal integration secret", true, "ntn_..."));
        services.AddNode<CreatePageReaction>();
        services.AddNode<NewPageInDatabaseTrigger>();

        Key(services, "todoist", "Todoist", "todoist", "#E44332", "Gestionnaire de tâches : créez des tâches et réagissez aux tâches ajoutées ou terminées.",
            "Dans Todoist : Paramètres > Intégrations > Développeur, copiez votre token d'API.",
            "https://app.todoist.com/app/settings/integrations/developer",
            new CredentialField("token", "Token d'API", true, null));
        services.AddNode<CreateTodoistTaskReaction>();
        services.AddNode<NewTodoistTaskTrigger>();
        services.AddNode<TodoistTaskCompletedTrigger>();

        Key(services, "airtable", "Airtable", "airtable", "#18BFFF", "Bases de données en ligne : créez des enregistrements et réagissez aux nouveaux enregistrements.",
            "Créez un Personal Access Token avec les scopes data.records:read et data.records:write, et l'accès à votre base.",
            "https://airtable.com/create/tokens",
            new CredentialField("token", "Personal access token", true, "pat..."));
        services.AddNode<CreateRecordReaction>();
        services.AddNode<NewRecordTrigger>();

        Key(services, "linear", "Linear", "linear", "#5E6AD2", "Suivi de tickets pour les équipes produit : créez des issues et réagissez aux nouvelles issues.",
            "Dans Linear : Settings > Account > Security & access > Personal API keys, créez une clé.",
            "https://linear.app/settings/account/security",
            new CredentialField("api_key", "Clé d'API", true, "lin_api_..."));
        services.AddNode<CreateLinearIssueReaction>();
        services.AddNode<NewLinearIssueTrigger>();

        Key(services, "asana", "Asana", "asana", "#F06A6A", "Gestion de projets : créez des tâches dans vos projets.",
            "Dans la console développeur Asana, créez un Personal Access Token et collez-le ici.",
            "https://app.asana.com/0/my-apps",
            new CredentialField("token", "Personal access token", true, null));
        services.AddNode<CreateAsanaTaskReaction>();

        Key(services, "clickup", "ClickUp", "clickup", "#7B68EE", "Plateforme de gestion de travail : créez des tâches dans vos listes.",
            "Dans ClickUp : avatar > Settings > Apps, générez un API Token personnel.",
            "https://app.clickup.com/settings/apps",
            new CredentialField("token", "API token", true, "pk_..."));
        services.AddNode<CreateClickUpTaskReaction>();

        Key(services, "jira", "Jira", "jira", "#0052CC", "Suivi de tickets Atlassian : créez des tickets et réagissez aux nouveaux tickets.",
            "Créez un API token Atlassian, puis indiquez l'adresse de votre site Jira, l'e-mail de votre compte et le token.",
            "https://id.atlassian.com/manage-profile/security/api-tokens",
            new CredentialField("site", "Site Jira", false, "votre-domaine.atlassian.net"),
            new CredentialField("email", "E-mail du compte", false, "vous@exemple.com"),
            new CredentialField("api_token", "API token", true, null));
        services.AddNode<CreateJiraIssueReaction>();
        services.AddNode<NewJiraIssueTrigger>();
        return services;
    }

    private static void Google(IServiceCollection services, string id, string name, string icon, string color, string description) =>
        services.AddService(new ServiceInfo(id, name, AuthKind.OAuth2)
        {
            Category = ServiceCategories.Google,
            Color = color,
            Icon = icon,
            Description = description,
            ConnectionServiceId = "gmail",
        });

    private static void Key(IServiceCollection services, string id, string name, string icon, string color, string description,
        string help, string helpUrl, params CredentialField[] fields) =>
        services.AddService(new ServiceInfo(id, name, AuthKind.ApiKey)
        {
            Category = ServiceCategories.Productivity,
            Color = color,
            Icon = icon,
            Description = description,
            AuthHelp = help,
            AuthHelpUrl = helpUrl,
            CredentialFields = fields,
        });
}

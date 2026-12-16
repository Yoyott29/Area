using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class QrCodeService
{
    public static IServiceCollection AddQrCodeService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("qrcode", "QR code", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#111827",
            Icon = null,
            Description = "Génère l'image d'un QR code à partir d'un texte ou d'une adresse.",
        });
        return services.AddNode<CreateQrCodeReaction>();
    }
}

public sealed record CreateQrCodeParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(900, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Texte ou adresse à encoder")] string Data,
    [property: Range(50, 1000, ErrorMessage = ValidationMessages.Range),
        Description("Côté de l'image en pixels"), DefaultValue(200)] int Size = 200);

public sealed record CreateQrCodeOutput(
    [property: Description("Adresse de l'image PNG du QR code")] string ImageUrl);

public sealed class CreateQrCodeReaction : Reaction<CreateQrCodeParams, CreateQrCodeOutput>
{
    public override string Type => "qrcode.create_qr_code";

    public override string Description => "Génère l'adresse de l'image d'un QR code.";

    protected override Task<CreateQrCodeOutput> ExecuteAsync(CreateQrCodeParams p, ReactionContext ctx, CancellationToken ct) =>
        Task.FromResult(new CreateQrCodeOutput(
            $"https://api.qrserver.com/v1/create-qr-code/?size={p.Size}x{p.Size}&data={Uri.EscapeDataString(p.Data)}"));
}

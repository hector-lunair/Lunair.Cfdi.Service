using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Infrastructure.Pac;

public class SolucionFactibleOptions
{
    public const string Section = "SolucionFactible";

    /// <summary>The address of the Timbrado service, without "?wsdl".</summary>
    [Required, Url]
    public string Url { get; set; } = "";

    [Required]
    public string Username { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

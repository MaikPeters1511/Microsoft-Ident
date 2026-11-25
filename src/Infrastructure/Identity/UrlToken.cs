using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace App.Infrastructure.Identity;

internal static class UrlToken
{
    public static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    public static bool TryDecode(string value, out string token)
    {
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value));
            return true;
        }
        catch (FormatException)
        {
            token = "";
            return false;
        }
    }
}

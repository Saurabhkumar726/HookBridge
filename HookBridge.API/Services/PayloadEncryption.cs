using System.Security.Cryptography;
using System.Text;

namespace HookBridge.API.Services;

public static class PayloadEncryption
{
    private static byte[] _key=SHA256.HashData(Encoding.UTF8.GetBytes("local-payload-encryption-key-change-before-production"));
    public static void Initialize(IConfiguration configuration)
    {
        var master=configuration["PayloadEncryption:Key"]??configuration["Jwt:Key"]??throw new InvalidOperationException("Configure PayloadEncryption:Key.");
        _key=SHA256.HashData(Encoding.UTF8.GetBytes(master));
    }
    public static string Encrypt(string plaintext)
    {
        if(string.IsNullOrEmpty(plaintext))return plaintext;
        var nonce=RandomNumberGenerator.GetBytes(12);var tag=new byte[16];var input=Encoding.UTF8.GetBytes(plaintext);var cipher=new byte[input.Length];
        using var aes=new AesGcm(_key,16);aes.Encrypt(nonce,input,cipher,tag);
        return "hbenc1:"+Convert.ToBase64String(nonce)+":"+Convert.ToBase64String(tag)+":"+Convert.ToBase64String(cipher);
    }
    public static string Decrypt(string stored)
    {
        if(!stored.StartsWith("hbenc1:",StringComparison.Ordinal))return stored;
        var parts=stored.Split(':',4);if(parts.Length!=4)throw new CryptographicException("Encrypted event payload format is invalid.");
        var nonce=Convert.FromBase64String(parts[1]);var tag=Convert.FromBase64String(parts[2]);var cipher=Convert.FromBase64String(parts[3]);var plaintext=new byte[cipher.Length];
        using var aes=new AesGcm(_key,16);aes.Decrypt(nonce,cipher,tag,plaintext);return Encoding.UTF8.GetString(plaintext);
    }
}

public static class SensitiveDataDetector
{
    private static readonly string[] SensitiveNames=["password","secret","token","api_key","apikey","access_key","card_number","ssn","social_security"];
    public static string[] Detect(string json)
    {
        using var document=System.Text.Json.JsonDocument.Parse(json);var warnings=new HashSet<string>(StringComparer.OrdinalIgnoreCase);Walk(document.RootElement,"$",warnings);return warnings.ToArray();
    }
    private static void Walk(System.Text.Json.JsonElement element,string path,HashSet<string> warnings)
    {
        if(element.ValueKind==System.Text.Json.JsonValueKind.Object)foreach(var property in element.EnumerateObject()){var child=path+"."+property.Name;if(SensitiveNames.Any(n=>property.Name.Contains(n,StringComparison.OrdinalIgnoreCase)))warnings.Add(child);Walk(property.Value,child,warnings);}
        else if(element.ValueKind==System.Text.Json.JsonValueKind.Array){var i=0;foreach(var item in element.EnumerateArray())Walk(item,$"{path}[{i++}]",warnings);}
    }
}

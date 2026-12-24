using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace HookBridge.API.Services;

public sealed class PasswordResetEmailUnavailableException : Exception
{
    public PasswordResetEmailUnavailableException() : base("Password reset email is not configured. Set the Email:SmtpHost and Email:From settings.") { }
}

public interface IPasswordResetEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(string recipient,string resetLink,CancellationToken cancellationToken);
    Task SendNoticeAsync(string recipient,string subject,string body,CancellationToken cancellationToken);
}

public sealed class PasswordResetEmailSender(IConfiguration configuration) : IPasswordResetEmailSender
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Email:SmtpHost"]) && !string.IsNullOrWhiteSpace(configuration["Email:From"]);

    public async Task SendAsync(string recipient,string resetLink,CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new PasswordResetEmailUnavailableException();
        await SendNoticeAsync(recipient,"Reset your HookBridge password",$"Use this one-time link to reset your HookBridge password. It expires in 30 minutes.\n\n{resetLink}\n\nIf you did not request this, you can ignore this email.",cancellationToken);
    }

    public async Task SendNoticeAsync(string recipient,string subject,string body,CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new PasswordResetEmailUnavailableException();
        var message=new MimeMessage();
        message.From.Add(MailboxAddress.Parse(configuration["Email:From"]!));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject=subject;
        message.Body=new TextPart("plain") { Text=body };
        var host=configuration["Email:SmtpHost"]!;
        var port=int.TryParse(configuration["Email:SmtpPort"],out var configuredPort)?configuredPort:587;
        using var client=new SmtpClient();
        await client.ConnectAsync(host,port,SecureSocketOptions.StartTls,cancellationToken);
        var username=configuration["Email:Username"];
        var password=configuration["Email:Password"];
        if(!string.IsNullOrWhiteSpace(username)) await client.AuthenticateAsync(username,password??string.Empty,cancellationToken);
        await client.SendAsync(FormatOptions.Default,new MailKit.SendRequest(message),cancellationToken);
        await client.DisconnectAsync(true,cancellationToken);
    }
}

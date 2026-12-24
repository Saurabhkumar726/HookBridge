using HookBridge.API.Entities;
using HookBridge.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HookBridge.API.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    private static readonly ValueComparer<string[]> StringArrayComparer = new(
        (left, right) => left!.SequenceEqual(right!),
        value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
        value => value.ToArray());

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<EventRecord> Events => Set<EventRecord>();
    public DbSet<WebhookDelivery> Deliveries => Set<WebhookDelivery>();
    public DbSet<TenantEnvironment> TenantEnvironments => Set<TenantEnvironment>();
    public DbSet<EventSchema> EventSchemas => Set<EventSchema>();
    public DbSet<TenantInvitation> TenantInvitations => Set<TenantInvitation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AlertSubscription> AlertSubscriptions => Set<AlertSubscription>();
    public DbSet<DeliveryAttempt> DeliveryAttempts => Set<DeliveryAttempt>();
    public DbSet<ApiKeyRateWindow> ApiKeyRateWindows => Set<ApiKeyRateWindow>();
    public DbSet<OperationalAlertRule> OperationalAlertRules => Set<OperationalAlertRule>();
    public DbSet<EndpointRevision> EndpointRevisions => Set<EndpointRevision>();
    public DbSet<FederatedIdentity> FederatedIdentities => Set<FederatedIdentity>();
    public DbSet<EndpointTemplate> EndpointTemplates => Set<EndpointTemplate>();
    public DbSet<DeliveryAnnotation> DeliveryAnnotations => Set<DeliveryAnnotation>();
    public DbSet<IncidentTimelineEntry> IncidentTimelineEntries => Set<IncidentTimelineEntry>();
    public DbSet<ScheduledReport> ScheduledReports => Set<ScheduledReport>();
    public DbSet<SupportAccessGrant> SupportAccessGrants => Set<SupportAccessGrant>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Tenant>().ToTable("Tenants").HasIndex(x => x.StatusPageSlug).IsUnique().HasFilter("[StatusPageSlug] <> ''");
        builder.Entity<User>().ToTable("Users").HasIndex(x => x.Email).IsUnique();
        builder.Entity<User>().HasOne(x => x.Tenant).WithMany(x => x.Users).HasForeignKey(x => x.TenantId);
        builder.Entity<RefreshToken>().ToTable("RefreshTokens").HasIndex(x => x.TokenHash).IsUnique();
        builder.Entity<PasswordResetToken>().ToTable("PasswordResetTokens").HasIndex(x => x.TokenHash).IsUnique();
        builder.Entity<PasswordResetToken>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        builder.Entity<ApiKey>().ToTable("ApiKeys").Property(x => x.Scopes)
            .HasConversion(value => string.Join(',', value), value => value.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Metadata.SetValueComparer(StringArrayComparer);
        builder.Entity<ApiKey>().HasIndex(x => x.KeyHash).IsUnique();
        builder.Entity<WebhookEndpoint>().ToTable("WebhookEndpoints").Property(x => x.EventTypes)
            .HasConversion(value => string.Join(',', value), value => value.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Metadata.SetValueComparer(StringArrayComparer);
        builder.Entity<EventRecord>().ToTable("Events").Property(x => x.PayloadJson)
            .HasConversion(value => PayloadEncryption.Encrypt(value), value => PayloadEncryption.Decrypt(value));
        builder.Entity<EventRecord>().HasIndex(x => new { x.TenantId, x.Environment, x.IdempotencyKey }).IsUnique();
        builder.Entity<WebhookDelivery>().ToTable("WebhookDeliveries");
        builder.Entity<WebhookDelivery>().HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventRecordId);
        builder.Entity<WebhookDelivery>().HasOne(x => x.Endpoint).WithMany().HasForeignKey(x => x.EndpointId);
        builder.Entity<WebhookDelivery>().HasIndex(x => new { x.Status, x.NextRetryAt });
        builder.Entity<WebhookDelivery>().HasIndex(x => new { x.TenantId, x.CreatedAt });
        builder.Entity<TenantEnvironment>().ToTable("TenantEnvironments").HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        builder.Entity<EventSchema>().ToTable("EventSchemas").HasIndex(x => new { x.TenantId, x.Environment, x.EventType }).IsUnique();
        builder.Entity<TenantInvitation>().ToTable("TenantInvitations").HasIndex(x => x.TokenHash).IsUnique();
        builder.Entity<AuditLog>().ToTable("AuditLogs").HasIndex(x => new { x.TenantId, x.CreatedAt });
        builder.Entity<AlertSubscription>().ToTable("AlertSubscriptions");
        builder.Entity<DeliveryAttempt>().ToTable("DeliveryAttempts").HasIndex(x => new { x.TenantId, x.DeliveryId, x.CreatedAt });
        builder.Entity<ApiKeyRateWindow>().ToTable("ApiKeyRateWindows").HasKey(x => new { x.ApiKeyId, x.WindowStart });
        builder.Entity<OperationalAlertRule>().ToTable("OperationalAlertRules").Property(x => x.Threshold).HasPrecision(8, 2);
        builder.Entity<EndpointRevision>().ToTable("EndpointRevisions").HasIndex(x => new { x.TenantId, x.EndpointId, x.CreatedAt });
        builder.Entity<FederatedIdentity>().ToTable("FederatedIdentities").HasIndex(x => new { x.Provider, x.Subject }).IsUnique();
        builder.Entity<EndpointTemplate>().ToTable("EndpointTemplates").HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        builder.Entity<DeliveryAnnotation>().ToTable("DeliveryAnnotations").HasIndex(x => new { x.TenantId, x.DeliveryId, x.CreatedAt });
        builder.Entity<IncidentTimelineEntry>().ToTable("IncidentTimelineEntries").HasIndex(x => new { x.TenantId, x.CreatedAt });
        builder.Entity<ScheduledReport>().ToTable("ScheduledReports").HasIndex(x => new { x.IsActive, x.NextRunAt });
        builder.Entity<SupportAccessGrant>().ToTable("SupportAccessGrants").HasIndex(x => new { x.TenantId, x.UserId, x.ExpiresAt });
    }
}

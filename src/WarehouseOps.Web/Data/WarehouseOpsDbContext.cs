using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Data;

public class WarehouseOpsDbContext(DbContextOptions<WarehouseOpsDbContext> options) : DbContext(options)
{
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<TransportTask> TransportTasks => Set<TransportTask>();
    public DbSet<TelemetryEvent> TelemetryEvents => Set<TelemetryEvent>();
    public DbSet<AnomalyEvent> AnomalyEvents => Set<AnomalyEvent>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<IncidentActivity> IncidentActivities => Set<IncidentActivity>();
    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
    public DbSet<CopilotSession> CopilotSessions => Set<CopilotSession>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Equipment>(e =>
        {
            e.ToTable("equipment");
            e.HasKey(x => x.Id);
            e.Property(x => x.ExternalReference).HasMaxLength(64).IsRequired();
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
            e.Property(x => x.Type).HasMaxLength(32).IsRequired();
            e.Property(x => x.TelemetrySource).HasMaxLength(64).IsRequired();
            e.Property(x => x.OperationalStatus).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.ExternalReference).IsUnique();
        });

        b.Entity<TelemetryEvent>(t =>
        {
            t.ToTable("telemetry_event");
            t.HasKey(x => x.Id);
            t.Property(x => x.MetricName).HasMaxLength(64).IsRequired();
            t.Property(x => x.Unit).HasMaxLength(32).IsRequired();
            t.Property(x => x.Source).HasMaxLength(64).IsRequired();
            t.Property(x => x.MetricValue).HasPrecision(12, 3);
            t.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            t.HasIndex(x => new { x.EquipmentId, x.MetricName, x.TimestampUtc });
            t.HasIndex(x => x.TimestampUtc);
        });

        b.Entity<AnomalyEvent>(a =>
        {
            a.ToTable("anomaly_event");
            a.HasKey(x => x.Id);
            a.Property(x => x.DetectionMethod).HasMaxLength(32).IsRequired();
            a.Property(x => x.MetricName).HasMaxLength(64).IsRequired();
            a.Property(x => x.Severity).HasMaxLength(16).IsRequired();
            a.Property(x => x.Explanation).HasMaxLength(500).IsRequired();
            a.Property(x => x.ObservedValue).HasPrecision(12, 3);
            a.Property(x => x.BaselineValue).HasPrecision(12, 3);
            a.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne(x => x.TelemetryEvent).WithMany().HasForeignKey(x => x.TelemetryEventId).OnDelete(DeleteBehavior.SetNull);
            a.HasIndex(x => new { x.EquipmentId, x.DetectedAtUtc });
            a.HasIndex(x => new { x.EquipmentId, x.MetricName, x.DetectionMethod, x.DetectedAtUtc });
        });

        b.Entity<Incident>(i =>
        {
            i.ToTable("incident");
            i.HasKey(x => x.Id);
            i.Property(x => x.Title).HasMaxLength(200).IsRequired();
            i.Property(x => x.Description).HasMaxLength(1000).IsRequired();
            i.Property(x => x.Severity).HasMaxLength(16).IsRequired();
            i.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            i.Property(x => x.AcknowledgedBy).HasMaxLength(64);
            i.Property(x => x.ResolutionNotes).HasMaxLength(2000);
            // PostgreSQL system column xmin as an optimistic concurrency token (operator action vs. detector update).
            i.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
            i.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            i.HasOne(x => x.AnomalyEvent).WithMany().HasForeignKey(x => x.AnomalyEventId).OnDelete(DeleteBehavior.SetNull);
            i.HasIndex(x => new { x.EquipmentId, x.Status });
            i.HasIndex(x => x.Status);
            i.HasIndex(x => x.CreatedAtUtc);
        });

        b.Entity<IncidentActivity>(a =>
        {
            a.ToTable("incident_activity");
            a.HasKey(x => x.Id);
            a.Property(x => x.ActionType).HasMaxLength(32).IsRequired();
            a.Property(x => x.Actor).HasMaxLength(64).IsRequired();
            a.Property(x => x.FromStatus).HasMaxLength(16);
            a.Property(x => x.ToStatus).HasMaxLength(16);
            a.Property(x => x.Comment).HasMaxLength(2000);
            a.HasOne(x => x.Incident).WithMany().HasForeignKey(x => x.IncidentId).OnDelete(DeleteBehavior.Restrict);
            a.HasIndex(x => new { x.IncidentId, x.TimestampUtc });
            a.HasIndex(x => x.TimestampUtc);
        });

        b.Entity<KnowledgeDocument>(k =>
        {
            k.ToTable("knowledge_document");
            k.HasKey(x => x.Id);
            k.Property(x => x.Title).HasMaxLength(200).IsRequired();
            k.Property(x => x.Source).HasMaxLength(128).IsRequired();
            k.Property(x => x.Content).HasMaxLength(8000).IsRequired();
            k.HasIndex(x => x.Source).IsUnique();
        });

        b.Entity<CopilotSession>(c =>
        {
            c.ToTable("copilot_session");
            c.HasKey(x => x.Id);
            c.Property(x => x.Question).HasMaxLength(500).IsRequired();
            c.Property(x => x.ResponseJson).HasColumnType("jsonb").IsRequired();
            c.Property(x => x.EvidenceReferencesJson).HasColumnType("jsonb").IsRequired();
            c.Property(x => x.Model).HasMaxLength(64).IsRequired();
            c.HasOne(x => x.Incident).WithMany().HasForeignKey(x => x.IncidentId).OnDelete(DeleteBehavior.SetNull);
            c.HasIndex(x => x.CreatedAtUtc);
            c.HasIndex(x => x.IncidentId);
        });

        b.Entity<TransportTask>(t =>
        {
            t.ToTable("transport_task");
            t.HasKey(x => x.Id);
            t.Property(x => x.ExternalTransportOrderId).HasMaxLength(128).IsRequired();
            t.Property(x => x.Status).HasMaxLength(32).IsRequired();
            t.Property(x => x.Source).HasMaxLength(32).IsRequired();
            t.HasOne(x => x.AssignedEquipment).WithMany().HasForeignKey(x => x.AssignedEquipmentId)
                .OnDelete(DeleteBehavior.SetNull);
            t.HasIndex(x => x.ExternalTransportOrderId).IsUnique();
            t.HasIndex(x => x.Status);
        });
    }
}

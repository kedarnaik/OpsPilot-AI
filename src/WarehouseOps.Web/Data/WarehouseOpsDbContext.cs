using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Data;

public class WarehouseOpsDbContext(DbContextOptions<WarehouseOpsDbContext> options) : DbContext(options)
{
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<TransportTask> TransportTasks => Set<TransportTask>();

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

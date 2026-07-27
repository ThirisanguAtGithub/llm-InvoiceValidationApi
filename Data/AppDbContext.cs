using Microsoft.EntityFrameworkCore;

namespace InvoiceValidationApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<PurchaseOrderEntity> PurchaseOrders => Set<PurchaseOrderEntity>();
    public DbSet<InvoiceEntity> Invoices => Set<InvoiceEntity>();
    public DbSet<ValidationResultEntity> ValidationResults => Set<ValidationResultEntity>();
}

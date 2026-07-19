using AccountService.Models;
using Microsoft.EntityFrameworkCore;

namespace AccountService.Data;

public sealed class AccountServiceDbContext : DbContext
{
    public AccountServiceDbContext(DbContextOptions<AccountServiceDbContext> options)
        : base(options)
    {
    }

    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();
    public DbSet<AccountTransactionEntity> Transactions => Set<AccountTransactionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccountEntity>()
            .HasIndex(a => a.AccountId)
            .IsUnique();

        modelBuilder.Entity<AccountTransactionEntity>()
            .HasIndex(t => t.EventId)
            .IsUnique();

        base.OnModelCreating(modelBuilder);
    }
}

using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Veterinarian> Veterinarians => Set<Veterinarian>();
    public DbSet<VeterinarianService> VeterinarianServices => Set<VeterinarianService>();
    public DbSet<VetAvailability> VetAvailabilities => Set<VetAvailability>();
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<Vaccination> Vaccinations => Set<Vaccination>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<VeterinarianService>().HasKey(x => new { x.VeterinarianId, x.ServiceId });
        b.Entity<VeterinarianService>().HasOne(x => x.Veterinarian)
            .WithMany(v => v.VeterinarianServices).HasForeignKey(x => x.VeterinarianId);
        b.Entity<VeterinarianService>().HasOne(x => x.Service)
            .WithMany(s => s.VeterinarianServices).HasForeignKey(x => x.ServiceId);

        b.Entity<Service>().Property(s => s.Price).HasPrecision(10, 2);
        b.Entity<Appointment>().Property(a => a.Price).HasPrecision(10, 2);

        // Randevusu olan kayıtlar yanlışlıkla silinmesin
        b.Entity<Appointment>().HasOne(a => a.Pet).WithMany(p => p.Appointments)
            .HasForeignKey(a => a.PetId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Appointment>().HasOne(a => a.Service).WithMany()
            .HasForeignKey(a => a.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Appointment>().HasOne(a => a.Veterinarian).WithMany(v => v.Appointments)
            .HasForeignKey(a => a.VeterinarianId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Pet>().HasOne(p => p.Owner).WithMany(u => u.Pets)
            .HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Veterinarian>().HasOne(v => v.User).WithMany()
            .HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<Appointment>().HasIndex(a => new { a.VeterinarianId, a.StartTime });
    }
}

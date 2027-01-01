using Microsoft.EntityFrameworkCore;

namespace XtremeIdiots.Portal.Repository.DataLib;

public partial class PortalDbContext
{
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlServer())
        {
            modelBuilder.Entity<VoiceIdentity>().Property(identity => identity.UniqueIdentifier)
                .UseCollation("Latin1_General_100_BIN2");
            modelBuilder.Entity<VoiceSession>().Property(session => session.ConnectionKey)
                .UseCollation("Latin1_General_100_BIN2");
        }

        // Filtered unique indexes allow one active code per profile, but historical rows are retained.
        // The reverse-engineered one-to-one relationship cannot represent that cardinality correctly.
        modelBuilder.Entity<UserProfile>().Ignore(u => u.ConnectedPlayerActivationCode);

        modelBuilder.Entity<ConnectedPlayerActivationCode>()
            .HasOne(code => code.UserProfile)
            .WithMany()
            .HasForeignKey(code => code.UserProfileId)
            .OnDelete(DeleteBehavior.ClientSetNull)
            .HasConstraintName("FK_dbo.ConnectedPlayerActivationCodes_dbo.UserProfiles_UserProfileId");

        // The filtered active-session index also permits multiple historical sessions.
        modelBuilder.Entity<GameServer>().Ignore(server => server.SiegeSession);
        modelBuilder.Entity<SiegeSession>()
            .HasOne(session => session.GameServer)
            .WithMany()
            .HasForeignKey(session => session.GameServerId)
            .OnDelete(DeleteBehavior.ClientSetNull)
            .HasConstraintName("FK_SiegeSessions_GameServers");
    }
}

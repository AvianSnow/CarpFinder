using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

//
// Contains model definitions for CarpFinder.
//

internal static class ModelCF
{
    public static void OnModelCreating(ModelBuilder modelBuilder)
    {
        // One vault for each class a player has banked with.
        modelBuilder.Entity<CFPhylacteryVault>()
            .HasIndex(v => new { v.UserId, v.ClassId })
            .IsUnique();
    }
}

/// <summary>
/// The XP and coins a player has banked in a Phylactery for one class. It outlasts rounds and characters.
/// </summary>
[Table("phylactery_vaults")]
public sealed class CFPhylacteryVault
{
    [Required, Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    /// <summary>The player it belongs to.</summary>
    [Required]
    public Guid UserId { get; set; }

    /// <summary>The <c>cfClass</c> prototype id whose characters may use it.</summary>
    [Required]
    public string ClassId { get; set; } = null!;

    public long StoredXp { get; set; }

    /// <summary>Coins, in copper.</summary>
    public long StoredGold { get; set; }

    /// <summary>When the player last started the day's countdown over.</summary>
    public DateTime LastTimerResetUtc { get; set; }

    /// <summary>Decay has been taken for every whole day up to here.</summary>
    public DateTime LastDecayProcessedUtc { get; set; }
}

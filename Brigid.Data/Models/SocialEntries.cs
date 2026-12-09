namespace Brigid.Data.Models;

/// <summary>A friend or an ignored Aisling, with the player's note and the day that the note was written.</summary>
public sealed record SocialEntry(string Name, string Note = "", DateOnly? NoteDate = null)
{
    /// <summary>The form of the day of a note, in the file and on the screen (the invariant culture).</summary>
    public const string DATE_FORMAT = "yyyy-MM-dd";
}

/// <summary>
///     A relation of the Family modal (BRIG-154). The spouse comes from the marriage function and the fae bond from the fae
///     bond function, so the player does not add or remove them; the player edits a parent and does not remove one.
/// </summary>
public enum FamilyRelation
{
    Parent,
    Spouse,
    FaeBond,
    Grandparent,
    Sibling,
    Child,
    Cousin,
    Aunt,
    Uncle
}

/// <summary>A member of the player's family.</summary>
public sealed record FamilyMember(FamilyRelation Relation, string Name);

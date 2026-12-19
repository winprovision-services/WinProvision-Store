// Portado de UniGetUI.Extensions.GitRepositories/GitModels.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-63).
namespace WinProvision.Contracts.Extensions;

/// <summary>Where a folder sits in git: the root of its working tree, and the main clone it belongs to.</summary>
/// <param name="Root">The top of the working tree that contains the folder.</param>
/// <param name="MainClonePath">The main working tree; equals <paramref name="Root"/> unless it is a linked worktree.</param>
/// <param name="IsLinkedWorktree">Whether the folder belongs to a worktree made by <c>git worktree add</c>.</param>
public sealed record GitRepositoryLocation(string Root, string MainClonePath, bool IsLinkedWorktree);

/// <summary>A working tree of a repository, as <c>git worktree list</c> reports it, with what makes it safe to remove.</summary>
/// <param name="Path">The worktree's folder.</param>
/// <param name="Head">The commit it has checked out, or null for a bare entry.</param>
/// <param name="Branch">The checked-out branch's short name, or null when detached.</param>
/// <param name="IsMain">Whether it is the main working tree, which cannot be removed.</param>
/// <param name="IsLocked">Whether it was locked with <c>git worktree lock</c>.</param>
/// <param name="IsPrunable">Whether its folder is gone and only its administrative entry is left.</param>
/// <param name="HasLocalChanges">Whether it has changed or untracked files, which a removal would delete.</param>
/// <param name="UniqueCommits">Commits on it that are not on the remote default branch; null when unknown.</param>
/// <param name="UpstreamGone">Whether its branch tracked a remote branch that has since been deleted, as after a merged pull request.</param>
/// <param name="LastCommitDate">When its checked-out commit was made.</param>
public sealed record GitWorktree(
    string Path,
    string? Head,
    string? Branch,
    bool IsMain,
    bool IsLocked,
    string? LockReason,
    bool IsPrunable,
    bool HasLocalChanges = false,
    int? UniqueCommits = null,
    bool UpstreamGone = false,
    DateTimeOffset? LastCommitDate = null)
{
    /// <summary>Everything committed on it is already on the remote default branch.</summary>
    public bool IsMerged => UniqueCommits == 0;
}

/// <summary>A local branch of a clone.</summary>
/// <param name="Name">Its short name, such as <c>feature/login</c>.</param>
/// <param name="Upstream">The remote branch it tracks, such as <c>origin/feature/login</c>; null when none.</param>
/// <param name="UpstreamGone">Whether the remote branch it tracked has since been deleted, as after a merged pull request.</param>
/// <param name="AheadOfUpstream">Commits not pushed to <paramref name="Upstream"/>.</param>
/// <param name="BehindUpstream">Commits on <paramref name="Upstream"/> not pulled into it.</param>
/// <param name="UniqueCommits">Commits on it that are not on the remote default branch; null when unknown.</param>
/// <param name="WorktreePath">The worktree it is checked out in, the main clone included; null when none.</param>
/// <param name="IsDefault">Whether it is the branch the clone is kept current on.</param>
public sealed record GitBranch(
    string Name,
    string? Upstream = null,
    bool UpstreamGone = false,
    int AheadOfUpstream = 0,
    int BehindUpstream = 0,
    int? UniqueCommits = null,
    DateTimeOffset? LastCommitDate = null,
    string Subject = "",
    string? WorktreePath = null,
    bool IsDefault = false)
{
    /// <summary>Everything committed on it is already on the remote default branch.</summary>
    public bool IsMerged => UniqueCommits == 0;
}

public sealed record GitOperationResult(bool Success, string Output);

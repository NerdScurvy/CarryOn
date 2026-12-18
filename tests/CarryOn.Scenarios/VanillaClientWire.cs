using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Atlas.Api;
using Vintagestory.API.MathTools;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Adapter over Atlas's decoded client observations for the vanilla server-to-client
    /// packets the reconciliation scenarios assert on: ExchangeBlock packets (block id per
    /// cell, the phantom-block eviction), BlockEntities packets (per-cell BE data, or the
    /// null-classname removal marker for cells with no server-side BE - the phantom-BE
    /// eviction), and IngameError packets (failure-code toasts).
    ///
    /// Atlas 0.16+ drains the player's dummy connection every server pass and drops packet
    /// kinds it does not decode, so a raw reflection-based buffer tap cannot observe these
    /// packets. The observation surface now decodes all three kinds, and this helper keeps
    /// the scenario-facing shape stable: scenarios still call player.Client.Clear() before
    /// the action, make no other Atlas observation calls in the window, and Tap() once at
    /// the end. The observations accumulate from that clear, not from the last read.
    /// </summary>
    public sealed class VanillaClientWire
    {
        /// <summary>One ExchangeBlock packet: the server-truth block id for a cell.</summary>
        public sealed record BlockUpdate(BlockPos Pos, int BlockId);

        /// <summary>One BlockEntities entry: BE data for a cell, or the removal
        /// marker (null classname) for a cell the server holds no BE at.</summary>
        public sealed record BlockEntityUpdate(BlockPos Pos, string? Classname, bool IsRemoval);

        /// <summary>
        /// One IngameError packet: the toast the server sent to the player.
        ///
        /// The packet carries three fields, and which ones are populated decides what the
        /// player actually reads. The client handler
        /// (<c>GeneralPacketHandler.HandleIngameError</c>) resolves the toast as:
        /// <list type="bullet">
        /// <item><see cref="Message"/> non-null -> shown <em>verbatim</em>, with no further
        /// lookup. This is what <c>CarryErrorHelper.SendError</c> does, since it passes a
        /// resolved string rather than null - so the locale that decides the wording is the
        /// one the <em>server</em> resolved in, which <c>SendError</c> takes from
        /// <c>IServerPlayer.LanguageCode</c> (the reading player's language) rather than
        /// from <c>Lang.CurrentLocale</c> (the server's own).</item>
        /// <item><see cref="Message"/> null -> the client looks up
        /// <c>ingameerror-&lt;Code&gt;</c> in its <em>own</em> locale and substitutes
        /// <see cref="LangParams"/> for <c>{0}</c>-style holes. This is what vanilla does:
        /// <c>ServerSystemBlockSimulation.HandleBlockPlaceOrBreak</c> calls
        /// <c>SendIngameError(code, null, claimant)</c>.</item>
        /// </list>
        ///
        /// The distinction matters for assertions. A server-text toast must be non-empty
        /// and must not contain a raw <c>{0}</c>, because nothing will ever format it - a
        /// literal brace reaches the HUD. A client-resolved toast must carry enough
        /// <see cref="LangParams"/> to fill every hole in its lang entry, or
        /// <c>TranslationService.TryFormat</c> throws on <c>string.Format</c>, swallows the
        /// exception, and returns the <em>unsubstituted</em> string, putting a literal
        /// <c>{0}</c> on screen.
        /// </summary>
        public sealed record IngameError(string Code, string? Message, IReadOnlyList<string> LangParams)
        {
            /// <summary>The server sent display text, which the client shows verbatim
            /// without any lang lookup or placeholder substitution.</summary>
            public bool HasServerText => Message != null;

            /// <summary>The client resolves this toast from its own lang file, using
            /// <see cref="LangParams"/> to fill <c>{0}</c>-style holes.</summary>
            public bool IsClientResolved => Message == null;

            /// <summary>
            /// The text as it will appear, or null when the client has to resolve it from
            /// its own lang entry (which the tap cannot see - that lookup happens in the
            /// client's process, not on this wire).
            /// </summary>
            public string? VerbatimText => Message;

            /// <summary>
            /// True when this toast would put a raw, unsubstituted <c>{0}</c> on screen -
            /// either because the server sent one inside <see cref="Message"/>, or because
            /// the client must format a lang entry containing one with no
            /// <see cref="LangParams"/> to fill it. Callers that know the lang entry for
            /// <see cref="Code"/> uses <c>{0}</c> should treat this as a hard failure.
            /// </summary>
            public bool HasUnsubstitutedPlaceholder
                => Message != null
                    ? Message.Contains("{0}", StringComparison.Ordinal)
                    : LangParams.Count == 0;
        }

        /// <summary>ExchangeBlock observations, oldest first.</summary>
        public IReadOnlyList<BlockUpdate> BlockUpdates { get; }

        /// <summary>BlockEntities entries, oldest first.</summary>
        public IReadOnlyList<BlockEntityUpdate> BlockEntityUpdates { get; }

        /// <summary>IngameError observations, oldest first.</summary>
        public IReadOnlyList<IngameError> Errors { get; }

        /// <summary>Always 0: the decoded observation surface has no bucket for the
        /// unrelated packets the old raw tap counted.</summary>
        public int OtherPackets { get; } = 0;

        private VanillaClientWire(
            IReadOnlyList<BlockUpdate> blockUpdates,
            IReadOnlyList<BlockEntityUpdate> blockEntityUpdates,
            IReadOnlyList<IngameError> errors)
        {
            BlockUpdates = blockUpdates;
            BlockEntityUpdates = blockEntityUpdates;
            Errors = errors;
        }

        /// <summary>
        /// Reads the player's decoded observations and returns them in the scenario-facing
        /// shape. The observations accumulate since the join or last Clear(), so a scenario
        /// that wants a window calls player.Client.Clear() before the action.
        /// </summary>
        public static VanillaClientWire Tap(ITestPlayer player)
        {
            IClientObservations observations = player.Client;
            var blockUpdates = observations.BlockUpdates()
                .Select(update => new BlockUpdate(update.Pos, update.BlockId))
                .ToArray();
            var blockEntityUpdates = observations.BlockEntityUpdates()
                .Select(update => new BlockEntityUpdate(update.Pos, update.Classname, update.IsRemoval))
                .ToArray();
            var errors = observations.IngameErrors()
                .Select(error => new IngameError(error.Code, error.Message, error.LangParams))
                .ToArray();

            return new VanillaClientWire(blockUpdates, blockEntityUpdates, errors);
        }

        /// <summary>At least one ExchangeBlock carried this exact position and
        /// block id (server truth), which is what evicts a client-side phantom
        /// block. Duplicate marks are legal (reconcile + failure bookkeeping can
        /// both mark message.Position), so "at least one" is the contract.</summary>
        public bool HasBlockUpdate(BlockPos pos, int expectedBlockId)
            => BlockUpdates.Any(u => u.Pos.Equals(pos) && u.BlockId == expectedBlockId);

        /// <summary>At least one BlockEntities entry is the removal marker for
        /// the cell (null classname + null data), which is what evicts a
        /// client-side phantom block entity.</summary>
        public bool HasBlockEntityRemoval(BlockPos pos)
            => BlockEntityUpdates.Any(u => u.Pos.Equals(pos) && u.IsRemoval);

        /// <summary>At least one BlockEntities entry carries BE data (non-null
        /// classname) for the cell - the server-authoritative BE the client
        /// should hold there.</summary>
        public bool HasBlockEntityData(BlockPos pos)
            => BlockEntityUpdates.Any(u => u.Pos.Equals(pos) && !u.IsRemoval);

        /// <summary>All IngameError packets carrying the given failure code.</summary>
        public IReadOnlyList<IngameError> ErrorsWithCode(string code)
            => Errors.Where(e => e.Code == code).ToArray();

        /// <summary>
        /// Every toast would render with no raw <c>{0}</c> on screen. True when the wire
        /// holds no packet that either embeds an unsubstituted placeholder in server text
        /// or is client-resolved with no <c>LangParams</c> to format with. A lang entry
        /// with no hole in it is unaffected by the second case, so this is a
        /// necessary-not-sufficient guard: it is the cheap always-safe assertion, and a
        /// caller that knows its entry uses <c>{0}</c> should assert on that toast's
        /// <see cref="IngameError.LangParams"/> directly.
        /// </summary>
        public bool NoUnsubstitutedPlaceholders()
            => !Errors.Any(e => e.HasUnsubstitutedPlaceholder);

        /// <summary>At least one toast carries display text from the server, verbatim.</summary>
        public bool HasServerTextError(string code)
            => ErrorsWithCode(code).Any(e => e.HasServerText);

        /// <summary>At least one toast with this code is client-resolved and carries
        /// display text the server resolved for the player's locale - i.e. it is not the
        /// localize-on-the-client shape vanilla uses.</summary>
        public bool HasClientResolvedError(string code)
            => ErrorsWithCode(code).Any(e => e.IsClientResolved);

        /// <summary>
        /// The toast the player reads for <paramref name="code"/>, whichever of the two
        /// shapes it arrived in: server text when present, otherwise the lang entry
        /// <c>ingameerror-&lt;code&gt;</c> filled with its params - the same composition
        /// <c>HandleIngameError</c> performs. Lets a scenario assert on wording instead of
        /// on wire shape. Returns null for an absent toast.
        /// </summary>
        public string? RenderedText(string code, Func<string, string[], string> resolveLang)
        {
            var error = ErrorsWithCode(code).FirstOrDefault();
            if (error is null) return null;
            if (error.HasServerText) return error.Message;

            var entry = resolveLang($"ingameerror-{error.Code}", error.LangParams.ToArray());
            return error.LangParams.Count == 0
                ? entry
                : TryFormat(entry, error.LangParams);
        }

        /// <summary>
        /// <c>string.Format</c> with the engine's failure semantics: on any exception
        /// <c>TranslationService.TryFormat</c> returns the raw value, so a hole that has no
        /// argument renders literally rather than throwing at the assertion site. Mirrors
        /// that so a scenario can assert on the same text the HUD would show, including
        /// the degenerate case.
        /// </summary>
        private static string TryFormat(string format, IReadOnlyList<string> args)
        {
            try
            {
                return string.Format(format, args.Cast<object>().ToArray());
            }
            catch (FormatException)
            {
                return format;
            }
        }

        /// <summary>Human-readable dump for assertion failure messages.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append($"vanilla wire: {BlockUpdates.Count} block updates, ")
              .Append($"{BlockEntityUpdates.Count} BE updates, ")
              .Append($"{Errors.Count} errors, {OtherPackets} other");
            foreach (var update in BlockUpdates)
                sb.Append($"\n  ExchangeBlock {update.Pos} -> {update.BlockId}");
            foreach (var update in BlockEntityUpdates)
                sb.Append(update.IsRemoval
                    ? $"\n  BlockEntity {update.Pos} -> removal (no server BE)"
                    : $"\n  BlockEntity {update.Pos} -> {update.Classname}");
            foreach (var error in Errors)
                sb.Append($"\n  IngameError '{error.Code}'")
                  .Append(error.HasServerText
                      ? $" serverText=\"{error.Message}\""
                      : $" clientResolved langParams=[{string.Join(", ", error.LangParams.Select(p => $"\"{p}\""))}]")
                  .Append(error.HasUnsubstitutedPlaceholder ? " RAW-{0}-RISK" : string.Empty);
            return sb.ToString();
        }
    }
}

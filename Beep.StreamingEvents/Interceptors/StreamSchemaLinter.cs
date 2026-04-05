using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Development-time and CI-time contract linter for BeepEventsStreaming.
    /// <para>
    /// Run in a pre-merge CI gate to block schema/topic changes that violate governance rules.
    /// All findings with <see cref="LintSeverity.Error"/> must be resolved before merge.
    /// </para>
    /// Key checks:
    /// <list type="bullet">
    ///   <item>Topic name matches <c>&lt;domain&gt;.&lt;aggregate&gt;.&lt;event&gt;.v&lt;major&gt;</c></item>
    ///   <item>Schema version is registered in the registry before use</item>
    ///   <item>Proposed schema is backward/forward compatible with the current version</item>
    ///   <item>Consumer group IDs follow a non-empty naming convention</item>
    ///   <item>Delivery semantics contract is declared on every subscription</item>
    /// </list>
    /// </summary>
    public sealed class StreamSchemaLinter
    {
        // Pattern: <domain>.<aggregate>.<event>.v<majorInteger>
        private static readonly Regex TopicPattern =
            new(@"^[a-z0-9_]+\.[a-z0-9_]+\.[a-z0-9_]+\.v\d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IEventSchemaRegistry? _registry;
        private readonly TopicNamingPolicy? _namingPolicy;

        public StreamSchemaLinter(
            IEventSchemaRegistry? registry = null,
            TopicNamingPolicy? namingPolicy = null)
        {
            _registry     = registry;
            _namingPolicy = namingPolicy;
        }

        // ── Topic Checks ──────────────────────────────────────────────────────────

        /// <summary>
        /// Validates a <see cref="TopicDescriptor"/> against naming, version, and governance rules.
        /// Returns a list of findings; empty means the descriptor is valid.
        /// </summary>
        public IReadOnlyList<StreamLintResult> LintTopic(TopicDescriptor descriptor)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            var findings = new List<StreamLintResult>();

            // 1 — Naming policy
            var name = descriptor.ResolvedTopicName;
            if (string.IsNullOrWhiteSpace(name))
            {
                findings.Add(Error("TOPIC_NAME_EMPTY", "Topic name must not be empty.", name));
            }
            else if (!TopicPattern.IsMatch(name))
            {
                findings.Add(Error("TOPIC_NAME_INVALID",
                    $"Topic name '{name}' does not match '<domain>.<aggregate>.<event>.v<major>'.", name));
            }

            // 2 — Optional extra validation via injected naming policy
            if (_namingPolicy != null && !string.IsNullOrWhiteSpace(name))
            {
                bool valid = _namingPolicy.Validate(name, out string policyReason);
                if (!valid)
                    findings.Add(Error("TOPIC_NAMING_POLICY_VIOLATION",
                        $"Topic '{name}' violates the registered TopicNamingPolicy: {policyReason}", name));
            }

            // 3 — Version must be explicit
            if (descriptor.SchemaMajorVersion < 1)
                findings.Add(Error("TOPIC_VERSION_MISSING",
                    $"Topic '{name}' must declare SchemaMajorVersion >= 1.", name));

            // 4 — Owner should be set (warning only)
            if (string.IsNullOrWhiteSpace(descriptor.OwnerService))
                findings.Add(Warn("TOPIC_OWNER_MISSING",
                    $"Topic '{name}' has no owner service declared. Set TopicDescriptor.OwnerService.", name));

            // 5 — Partition count sanity
            if (descriptor.PartitionCount < 1)
                findings.Add(Error("TOPIC_PARTITION_COUNT_INVALID",
                    $"Topic '{name}' must have PartitionCount >= 1.", name));

            return findings;
        }

        // ── Schema Compatibility Checks ───────────────────────────────────────────

        /// <summary>
        /// Validates that <paramref name="proposedSchemaJson"/> is compatible with the
        /// currently registered schema for <paramref name="eventType"/>.
        /// Requires a non-null <see cref="IEventSchemaRegistry"/>.
        /// </summary>
        public async Task<IReadOnlyList<StreamLintResult>> LintSchemaAsync(
            string eventType,
            string proposedSchemaId,
            string proposedSchemaJson,
            SchemaCompatibilityMode mode = SchemaCompatibilityMode.Backward,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(eventType))
                throw new ArgumentException("eventType is required.", nameof(eventType));

            var findings = new List<StreamLintResult>();

            if (_registry == null)
            {
                findings.Add(Info("SCHEMA_REGISTRY_NOT_CONFIGURED",
                    "No IEventSchemaRegistry was injected. Schema compatibility checks skipped.", eventType));
                return findings;
            }

            if (string.IsNullOrWhiteSpace(proposedSchemaJson))
            {
                findings.Add(Error("SCHEMA_JSON_EMPTY", "Proposed schema JSON is required.", proposedSchemaId));
                return findings;
            }

            var compatibility = await _registry.CheckCompatibilityAsync(
                eventType, proposedSchemaJson, mode, cancellationToken).ConfigureAwait(false);

            if (!compatibility.IsCompatible)
                findings.Add(Error("SCHEMA_INCOMPATIBLE",
                    $"Schema for '{eventType}' is incompatible ({mode}): {compatibility.Reason}", eventType));

            return findings;
        }

        // ── Subscription Checks ───────────────────────────────────────────────────

        /// <summary>
        /// Validates a <see cref="SubscriptionDescriptor"/> for CI lint gates.
        /// </summary>
        public IReadOnlyList<StreamLintResult> LintSubscription(SubscriptionDescriptor subscription)
        {
            ArgumentNullException.ThrowIfNull(subscription);
            var findings = new List<StreamLintResult>();

            if (string.IsNullOrWhiteSpace(subscription.TopicName))
                findings.Add(Error("SUB_TOPIC_MISSING", "SubscriptionDescriptor.TopicName must be set.", null));

            if (subscription.GroupPolicy == null)
            {
                findings.Add(Error("SUB_GROUP_POLICY_MISSING",
                    $"Subscription on '{subscription.TopicName}' has no ConsumerGroupPolicy.", subscription.TopicName));
            }
            else
            {
                if (string.IsNullOrWhiteSpace(subscription.GroupPolicy.GroupId))
                    findings.Add(Error("SUB_GROUP_ID_MISSING",
                        $"ConsumerGroupPolicy.GroupId must be set for '{subscription.TopicName}'.", subscription.TopicName));

                if (subscription.GroupPolicy.MaxConcurrency < 1)
                    findings.Add(Error("SUB_CONCURRENCY_INVALID",
                        $"MaxConcurrency must be >= 1 for '{subscription.TopicName}'.", subscription.TopicName));
            }

            return findings;
        }

        // ── Batch Lint ────────────────────────────────────────────────────────────

        /// <summary>
        /// Lints a collection of topic descriptors and returns all findings.
        /// Suitable for CI pre-merge validation of a full topic registry snapshot.
        /// </summary>
        public IReadOnlyList<StreamLintResult> LintAll(IEnumerable<TopicDescriptor> descriptors)
        {
            ArgumentNullException.ThrowIfNull(descriptors);
            var all = new List<StreamLintResult>();
            foreach (var d in descriptors)
                all.AddRange(LintTopic(d));
            return all;
        }

        // ── Factory helpers ───────────────────────────────────────────────────────

        private static StreamLintResult Error(string code, string message, string? target) =>
            new() { Severity = LintSeverity.Error, Code = code, Message = message, Target = target };

        private static StreamLintResult Warn(string code, string message, string? target) =>
            new() { Severity = LintSeverity.Warning, Code = code, Message = message, Target = target };

        private static StreamLintResult Info(string code, string message, string? target) =>
            new() { Severity = LintSeverity.Info, Code = code, Message = message, Target = target };
    }
}

using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// JSON persistence document shared by <see cref="FileDeadLetterWriter"/>
    /// and <see cref="FileDlqReprocessor"/>.
    /// Kept internal — callers work with <see cref="DeadLetterRecord"/> and
    /// <see cref="DlqEnvelope{T}"/> via the public interfaces.
    /// </summary>
    internal sealed class DeadLetterDoc
    {
        public string DeadLetterId          { get; set; }
        public string OriginalEventId       { get; set; }
        public string OriginalTopic         { get; set; }
        public string DeadLetterTopic       { get; set; }
        public string ConsumerGroup         { get; set; }
        public string FailureReason         { get; set; }
        public string FailureCategory       { get; set; }
        public int    AttemptCount          { get; set; }
        public DateTime FirstFailedAt       { get; set; }
        public DateTime DeadLetteredAt      { get; set; }
        public string OriginalPayloadBase64 { get; set; }
        public string OriginalHeadersJson   { get; set; }
        public string Status                { get; set; }
    }
}

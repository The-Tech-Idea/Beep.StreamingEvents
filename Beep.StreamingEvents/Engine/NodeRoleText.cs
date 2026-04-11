using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    internal static class NodeRoleText
    {
        public static bool TryParse(string? value, out NodeRole role)
        {
            if (!string.IsNullOrWhiteSpace(value)
                && Enum.TryParse(value.Trim(), ignoreCase: true, out role)
                && Enum.IsDefined(role))
            {
                return true;
            }

            role = default;
            return false;
        }

        public static NodeRole ParseOrDefault(string? value, NodeRole defaultRole = NodeRole.Broker)
            => TryParse(value, out var role) ? role : defaultRole;

        public static string DescribeAllowedValues()
            => string.Join(", ", Enum.GetNames<NodeRole>());
    }
}
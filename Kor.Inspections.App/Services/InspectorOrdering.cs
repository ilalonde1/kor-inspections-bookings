using System;
using System.Collections.Generic;
using System.Linq;
using Kor.Inspections.App.Data.Models;

namespace Kor.Inspections.App.Services
{
    /// <summary>Order of names in the admin assign drop-down.</summary>
    public static class InspectorOrdering
    {
        /// <summary>
        /// Inspectors whose email is in <paramref name="firstEmails"/> come first, in that
        /// list's order; everyone else follows by display name.
        /// </summary>
        public static List<Inspector> ForAssignment(
            IEnumerable<Inspector> inspectors,
            IReadOnlyList<string> firstEmails)
        {
            int Rank(Inspector inspector)
            {
                for (var i = 0; i < firstEmails.Count; i++)
                {
                    if (string.Equals(firstEmails[i].Trim(), inspector.Email, StringComparison.OrdinalIgnoreCase))
                        return i;
                }

                return int.MaxValue;
            }

            return inspectors
                .OrderBy(Rank)
                .ThenBy(i => i.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}

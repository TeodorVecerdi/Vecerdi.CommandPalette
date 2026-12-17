using System;
using System.Collections.Generic;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The items used most recently, by id, most recent first. The palette lists them first when nothing is typed, and
/// gives them a small bonus while searching (#680).
/// </summary>
public sealed class PaletteRecency {
    private readonly List<string> m_Ids = [];
    private readonly int m_Capacity;

    public PaletteRecency(int capacity = 200) {
        m_Capacity = Math.Max(1, capacity);
    }

    /// <summary>Raised after <see cref="Touch"/> changed the order, for whoever stores it.</summary>
    public event Action? Changed;

    /// <summary>The ids, most recent first.</summary>
    public IReadOnlyList<string> Ids => m_Ids;

    /// <summary>Record that the item was just used.</summary>
    public void Touch(string id) {
        if (m_Ids.Count > 0 && m_Ids[0] == id) return;

        m_Ids.Remove(id);
        m_Ids.Insert(0, id);
        if (m_Ids.Count > m_Capacity) m_Ids.RemoveRange(m_Capacity, m_Ids.Count - m_Capacity);
        Changed?.Invoke();
    }

    /// <summary>How many items were used more recently than this one, or -1 if it isn't on record.</summary>
    public int RankOf(string id) => m_Ids.IndexOf(id);

    /// <summary>Replace the record with stored ids, most recent first.</summary>
    public void Load(IEnumerable<string> ids) {
        m_Ids.Clear();
        foreach (var id in ids) {
            if (id.Length > 0 && !m_Ids.Contains(id) && m_Ids.Count < m_Capacity) m_Ids.Add(id);
        }
    }
}

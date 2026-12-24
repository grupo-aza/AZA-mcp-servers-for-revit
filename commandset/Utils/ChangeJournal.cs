namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Remembers the AZAMCP changes that are still on top of each document's undo list, newest last.
    /// Revit can only undo its most recent action, so anything else changing the document makes the
    /// remembered changes unreachable: undoing would take away someone else's work instead.
    /// </summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit. Used only on Revit's thread.</remarks>
    public sealed class ChangeJournal
    {
        public sealed class Entry
        {
            public string Command { get; set; }
            public DateTime MadeAt { get; set; }
            public ModelChanges Changes { get; set; }
        }

        private readonly Dictionary<int, List<Entry>> _entries = new Dictionary<int, List<Entry>>();
        private readonly HashSet<int> _overtaken = new HashSet<int>();

        public void Add(int document, Entry entry)
        {
            if (!_entries.TryGetValue(document, out List<Entry> entries))
            {
                _entries[document] = entries = new List<Entry>();
            }

            entries.Add(entry);
            _overtaken.Remove(document);
        }

        /// <summary>Something other than a recorded change altered the document.</summary>
        public void ChangedOutside(int document)
        {
            if (_entries.Remove(document))
            {
                _overtaken.Add(document);
            }
        }

        /// <summary>The change Revit would undo next, or null when it isn't one of ours.</summary>
        public Entry Last(int document) =>
            _entries.TryGetValue(document, out List<Entry> entries) && entries.Count > 0 ? entries[entries.Count - 1] : null;

        public void RemoveLast(int document)
        {
            if (_entries.TryGetValue(document, out List<Entry> entries) && entries.Count > 0)
            {
                entries.RemoveAt(entries.Count - 1);
            }
        }

        /// <summary>True when there were recorded changes, but the document has been altered since.</summary>
        public bool WasOvertaken(int document) => _overtaken.Contains(document);
    }

    /// <summary>Ids of the elements one command added, modified and deleted.</summary>
    public sealed class ModelChanges
    {
        public HashSet<long> Added { get; } = new HashSet<long>();
        public HashSet<long> Modified { get; } = new HashSet<long>();
        public HashSet<long> Deleted { get; } = new HashSet<long>();

        /// <summary>How many transactions were committed; each is one step in Revit's undo list.</summary>
        public int Transactions { get; private set; }

        public bool Any => Added.Count + Modified.Count + Deleted.Count > 0;

        /// <summary>Adds one transaction, keeping only its net effect together with the earlier ones.</summary>
        public void Add(IEnumerable<long> added, IEnumerable<long> modified, IEnumerable<long> deleted)
        {
            Transactions++;
            Added.UnionWith(added);
            Modified.UnionWith(modified);
            foreach (long id in deleted)
            {
                Modified.Remove(id);
                if (!Added.Remove(id))
                {
                    Deleted.Add(id);
                }
            }

            Modified.ExceptWith(Added);
        }
    }
}

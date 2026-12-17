using PromptMatrixStudio.Models;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    internal sealed class DraftReplacement
    {
        public TextVariantSet Row { get; }
        public string[] Original { get; }
        public string[] Generated { get; }

        public DraftReplacement(TextVariantSet row)
        {
            Row = row;
            Original = row.Drafts.Select(d => d.Text).ToArray();
            Generated = new string[Original.Length];
        }

        public bool Pending(int i) => Generated[i] == null && Row.Drafts[i].Text == Original[i];
        public bool CanRestore(int i) => Generated[i] != null && Row.Drafts[i].Text == Generated[i];
        public IEnumerable<int> Indices => Enumerable.Range(0, Original.Length);
        public int Restore()
        {
            var indices = Indices.Where(CanRestore).ToArray();
            foreach (var i in indices) Row.Drafts[i].Text = Original[i];
            return indices.Length;
        }
    }
}

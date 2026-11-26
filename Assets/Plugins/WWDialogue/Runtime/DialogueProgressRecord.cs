using System;
using UnityEngine;

namespace WWDialogue
{
    [Serializable]
    public sealed class DialogueProgressRecord
    {
        [SerializeField] private string id;
        [SerializeField] private int count;

        public string Id => id;
        public int Count => count;

        public DialogueProgressRecord(string id, int count)
        {
            this.id = id;
            this.count = count;
        }
    }
}

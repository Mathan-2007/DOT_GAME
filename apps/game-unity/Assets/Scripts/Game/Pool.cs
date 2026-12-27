// Fixed-size GameObject pool. Every instance is created up front (Prewarm, before the run);
// Get() never instantiates. When empty it returns null and logs once, so a run never
// stutters on Instantiate().
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotBoard.Game
{
    public sealed class Pool
    {
        public string Name { get; }
        public int Capacity { get; }
        public int Active => Capacity - free.Count;
        public int Peak { get; private set; }

        readonly Stack<GameObject> free;
        bool warned;

        public Pool(string name, int capacity, Transform parent, Func<Transform, GameObject> create)
        {
            Name = name; Capacity = capacity;
            free = new Stack<GameObject>(capacity);
            var root = new GameObject(name + " Pool").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < capacity; i++)
            {
                var go = create(root);
                go.name = name + " " + i;
                go.SetActive(false);
                free.Push(go);
            }
        }

        public GameObject Get()
        {
            if (free.Count == 0)
            {
                if (!warned) { warned = true; Debug.LogWarning($"[Dot Board] {Name} pool empty ({Capacity}); skipping. Raise TrackBudget if this config needs more."); }
                return null;
            }
            var go = free.Pop();
            go.SetActive(true);
            Peak = Math.Max(Peak, Active);
            return go;
        }

        public void Release(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            free.Push(go);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public interface IHasGauges { Gauge GetGauge(string id); }

    /// A generic meter (SYSTEMS.md: 计量条) for rage, heat, charge levels ...
    /// Value 0..max, optional decay after a pause, and levels: crossing a threshold upward or downward
    /// raises LevelChanged, which is how rage enters frenzy / vajra forms or heat forces a cool-down.
    public class Gauge
    {
        public readonly string id;
        public string name;
        public float max = 100f;
        public float decayPerSecond;      // drains this fast ...
        public float decayDelay = 1.5f;   // ... after this long without gaining
        public readonly List<float> thresholds = new List<float>();   // ascending

        public float Value { get; private set; }
        public int Level { get; private set; }
        public float Fraction => max > 0 ? Value / max : 0f;
        public event Action<Gauge, int, int> LevelChanged;   // (gauge, old level, new level)

        float sinceGain;

        public Gauge(string id, float max, params float[] levelAt)
        {
            this.id = id; this.max = max; name = id;
            thresholds.AddRange(levelAt);
        }

        public void Add(float amount)
        {
            if (amount > 0) sinceGain = 0f;
            Set(Value + amount);
        }

        public void Set(float v)
        {
            Value = Mathf.Clamp(v, 0f, max);
            int lvl = 0;
            foreach (var t in thresholds) if (Value >= t) lvl++;
            if (lvl != Level) { int old = Level; Level = lvl; LevelChanged?.Invoke(this, old, lvl); }
        }

        public void Tick(float dt)
        {
            sinceGain += dt;
            if (decayPerSecond > 0 && sinceGain >= decayDelay && Value > 0) Set(Value - decayPerSecond * dt);
        }
    }
}

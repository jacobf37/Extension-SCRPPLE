using Landis.Core;
using System;
using System.Collections.Generic;

namespace Landis.Extension.SocialClimateFire
{
    /// <summary>
    /// Draws items at random in proportion to integer weights, using the core's random number generator.
    /// Replaces Ether.WeightedSelector, which reduced every draw to one of 1,000 seeds and so could
    /// only ever return about 1,000 different sites from an ignition map.
    /// </summary>
    public class IgnitionSelector<T>
    {
        private readonly ICore modelCore;
        private readonly List<T> items = new List<T>();
        private readonly List<long> cumulativeWeights = new List<long>();
        private long totalWeight = 0;

        public IgnitionSelector(ICore modelCore)
        {
            this.modelCore = modelCore;
        }

        /// <summary>Adds an item. Items without a positive weight can never be drawn, so they are skipped.</summary>
        public void Add(T item, int weight)
        {
            if (weight <= 0)
                return;

            totalWeight += weight;
            items.Add(item);
            cumulativeWeights.Add(totalWeight);
        }

        public T Select()
        {
            if (items.Count == 0)
                throw new InvalidOperationException("No sites have a positive ignition weight.");

            // A whole number from 1 to totalWeight; the item it falls in is the first whose cumulative weight reaches it.
            long draw = Math.Min((long)(modelCore.GenerateUniform() * totalWeight) + 1, totalWeight);
            int index = cumulativeWeights.BinarySearch(draw);

            return items[index >= 0 ? index : ~index];
        }
    }
}

using System;
using System.Collections.Generic;

namespace RevitCDE.Core.Functional
{
    /// <summary>
    /// Extensiones de composición funcional puras compatibles con netstandard2.0, net48 y net10.
    /// </summary>
    public static class FunctionalExtensions
    {
        public static TOut Pipe<TIn, TOut>(this TIn input, Func<TIn, TOut> transform) =>
            transform(input);

        public static Option<T> ToOption<T>(this T value) where T : class =>
            value != null ? Option<T>.Some(value) : Option<T>.None;

        public static Option<T> TryExecute<T>(Func<T> producer)
        {
            try
            {
                return Option<T>.Some(producer());
            }
            catch
            {
                return Option<T>.None;
            }
        }

        public static IEnumerable<TSource> DistinctByKey<TSource, TKey>(
            this IEnumerable<TSource> source,
            Func<TSource, TKey> keySelector,
            IEqualityComparer<TKey> comparer = null)
        {
            var seen = new HashSet<TKey>(comparer ?? EqualityComparer<TKey>.Default);
            foreach (var item in source)
            {
                if (seen.Add(keySelector(item)))
                {
                    yield return item;
                }
            }
        }
    }
}

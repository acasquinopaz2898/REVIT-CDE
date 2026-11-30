using System;

namespace RevitCDE.Core.Functional
{
    /// <summary>
    /// Tipo funcional Result (Railway-Oriented Programming) sin dependencias externas.
    /// Evita excepciones para control de flujo y nulos implícitos.
    /// </summary>
    public readonly struct Result<T, TError>
    {
        public bool IsSuccess { get; }
        public T Value { get; }
        public TError Error { get; }

        private Result(bool isSuccess, T value, TError error)
        {
            IsSuccess = isSuccess;
            Value = value;
            Error = error;
        }

        public static Result<T, TError> Ok(T value) => new Result<T, TError>(true, value, default(TError));
        public static Result<T, TError> Fail(TError error) => new Result<T, TError>(false, default(T), error);

        public Result<TNext, TError> Map<TNext>(Func<T, TNext> mapper) =>
            IsSuccess ? Result<TNext, TError>.Ok(mapper(Value)) : Result<TNext, TError>.Fail(Error);

        public Result<TNext, TError> Bind<TNext>(Func<T, Result<TNext, TError>> binder) =>
            IsSuccess ? binder(Value) : Result<TNext, TError>.Fail(Error);

        public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<TError, TOut> onFailure) =>
            IsSuccess ? onSuccess(Value) : onFailure(Error);

        public T ValueOr(T fallback) => IsSuccess ? Value : fallback;
    }

    /// <summary>
    /// Tipo funcional Option para representar valores opcionales de forma explícita e inmutable.
    /// </summary>
    public readonly struct Option<T>
    {
        public bool HasValue { get; }
        public T Value { get; }

        private Option(bool hasValue, T value)
        {
            HasValue = hasValue;
            Value = value;
        }

        public static Option<T> Some(T value) =>
            value != null ? new Option<T>(true, value) : None;

        public static Option<T> None => new Option<T>(false, default(T));

        public Option<TNext> Map<TNext>(Func<T, TNext> mapper) =>
            HasValue ? Option<TNext>.Some(mapper(Value)) : Option<TNext>.None;

        public Option<TNext> Bind<TNext>(Func<T, Option<TNext>> binder) =>
            HasValue ? binder(Value) : Option<TNext>.None;

        public TOut Match<TOut>(Func<T, TOut> onSome, Func<TOut> onNone) =>
            HasValue ? onSome(Value) : onNone();

        public T ValueOr(T fallback) => HasValue ? Value : fallback;
    }
}

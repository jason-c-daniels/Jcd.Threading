using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable HeapView.DelegateAllocation
// ReSharper disable HeapView.ClosureAllocation
// ReSharper disable HeapView.ObjectAllocation.Evident
// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global
// ReSharper disable UnusedMethodReturnValue.Global

namespace Jcd.Threading.SynchronizedValues;

/// <summary>
/// Provides a generic mechanism for setting, getting, acting on, and altering values
/// shared among tasks and threads, utilizing a <see cref="ReaderWriterLockSlim"/> for synchronization.
/// Since <see cref="ReaderWriterLockSlim"/> is thread-affine you must abide by all the usual
/// behaviors of using that class. (don't dispose of it in a different thread if
/// a lock is currently held)
///  
/// </summary>
/// <param name="val">The value to initialize this to</param>
/// <typeparam name="T">The data type to synchronize access to.</typeparam>
/// <remarks>
/// <para>
/// While this provides a method of easily ensuring any one shared value is appropriately
/// locked during setting or getting, you still need to thoroughly understand your
/// use case. For example, having two <see cref="ReaderWriterLockSlimValue{T}"/> instances accessed
/// by two different threads, in rapid succession, in different orders can cause
/// potentially unexpected results.
/// </para>
/// <para>
/// In cases where the pair/tuple must be consistent at all times across all accesses,
/// consider creating a struct containing the necessary fields/properties and wrapping
/// that in a <see cref="ReaderWriterLockSlimValue{T}"/> instead of each individual field/property.
/// </para>
/// <para>
/// As well this implementation uses <see cref="ReaderWriterLockSlim"/> and requires `Dispose` to be
/// called. Either implement <see cref="IDisposable"/> or call it directly at the appropriate
/// time. See the documentation for <see cref="ChangeValue"/>, for recursive reentrancy
/// considerations. <i>(i.e. don't try it!)</i>
/// </para>
/// <para>
/// NB: If using a reference type for the underlying value, ensure your reference
/// type appropriately synchronizes access to its own data. In this case these
/// types only restrict access to the reference, not the data contained within
/// the reference type.
/// </para>
/// </remarks>
public sealed class ReaderWriterLockSlimValue<T>
(

   // ReSharper disable once NullableWarningSuppressionIsUsed
   T val = default!
) : IDisposable
{
   private readonly ReaderWriterLockSlim @lock = new(LockRecursionPolicy.NoRecursion);
   private          T                    val   = val;

   /// <inheritdoc />
   public void Dispose() { @lock.Dispose(); }

   #region properties and accessors

   /// <summary>
   /// Get or sets the synchronized value.
   /// </summary>
   /// <example>
   /// <code>
   /// var sv = new ReaderWriterLockSlimValue&lt;int&gt;(15);
   /// 
   /// // get the value
   /// var theValue = sv.Value;
   ///
   /// // set the value
   /// sv.Value = theValue + 10;
   /// 
   /// </code>
   /// </example>
   public T Value
   {
      [MethodImpl(MethodImplOptions.AggressiveInlining)]
      get => GetValue();

      [MethodImpl(MethodImplOptions.AggressiveInlining)]
      set => SetValue(value);
   }

   /// <summary>
   /// Retrieves the current value. If another thread edits the value, moment later a subsequent
   /// call will yield a different result. 
   /// </summary>
   /// <returns>The current value as of establishing the lock.</returns>
   /// <example>
   /// <code>
   /// var sv = new ReaderWriterLockSlimValue&lt;int&gt;(15);
   /// 
   /// // get the value
   /// var result = sv.GetValue(20);
   /// 
   /// </code>
   /// </example>
   [MethodImpl(MethodImplOptions.AggressiveInlining)]
   public T GetValue()
   {
      var lockTaken = false;

      try
      {
         @lock.EnterReadLock();
         lockTaken = true;
         var result = val;

         return result;
      }
      finally
      {
         if (lockTaken) @lock.ExitReadLock();
      }
   }

   /// <summary>
   /// Gets the value in an async friendly manner.
   /// </summary>
   /// <returns>A <see cref="Task{T}"/> containing the retrieved value.</returns>
   /// <example>
   /// <code>
   /// var sv = new ReaderWriterLockSlimValue&lt;int&gt;(15);
   /// 
   /// // get the value
   /// var result = await sv.GetValueAsync();
   /// 
   /// </code>
   /// </example>
   [MethodImpl(MethodImplOptions.AggressiveInlining)]
   public Task<T> GetValueAsync()
   {
      var lockTaken = false;

      try
      {
         @lock.EnterReadLock();
         lockTaken = true;
         var result = val;

         return Task.FromResult(result);
      }
      finally
      {
         if (lockTaken) @lock.ExitReadLock();
      }
   }

   /// <summary>
   /// Sets the current value to the provided value.
   /// </summary>
   /// <param name="value">The provided value.</param>
   /// <returns>The provided value.</returns>
   /// <example>
   /// <code>
   /// var sv = new ReaderWriterLockSlimValue&lt;int&gt;();
   /// 
   /// // set the value to 10.
   /// var result = sv.SetValue(10);
   /// 
   /// // set the value to 20.
   /// result = sv.SetValue(20);
   /// 
   /// </code>
   /// </example>
   [MethodImpl(MethodImplOptions.AggressiveInlining)]
   public T SetValue(T value)
   {
      var lockTaken = false;

      try
      {
         @lock.EnterWriteLock();
         lockTaken = true;

         return val = value;
      }
      finally
      {
         if (lockTaken) @lock.ExitWriteLock();
      }
   }

   /// <summary>
   /// Calls the provided function, passing in the current value, and assigns the result
   /// of the function call, to the current value. <b>This is not recursively reentrant.
   /// see remarks for details.</b>
   /// </summary>
   /// <param name="func">
   /// A function to call which receives the current value, modifies it, and returns the
   /// modified result.
   /// </param>
   /// <returns>The modified value.</returns>
   /// <example>
   /// Standard usage: pass in a function to manipulate the current value.
   /// <code>
   /// var sv = new ReaderWriterLockSlimValue&lt;int&gt;();
   /// 
   /// // increment the value by one.
   /// var changedValue = sv.ChangeValue(x => x + 1);
   /// 
   /// // increment the value by two.
   /// changedValue = sv.ChangeValue(x => x + 2);
   /// 
   /// </code>
   /// </example>
   /// <remarks>
   /// <para>
   /// <b>WARNING:</b>This is <b>not</b> a recursively reentrant method. Never write code like
   /// the following.
   /// </para>
   /// <code>
   /// var sv=new ReaderWriterLockSlimValue&lt;int&gt;(10);
   ///
   /// // deadlock yourself in a single line of code!
   /// var changedValue = sv.ChangeValue(x=>sv.Value+10);
   /// </code>
   /// </remarks>
   [MethodImpl(MethodImplOptions.AggressiveInlining)]
   public T ChangeValue(Func<T, T>? func)
   {
      if (func == null) return Value;

      var lockTaken = false;

      try
      {
         @lock.EnterWriteLock();
         lockTaken = true;
         var result = val = func(val);

         return result;
      }
      finally
      {
         if (lockTaken) @lock.ExitWriteLock();
      }
   }

   #endregion
}
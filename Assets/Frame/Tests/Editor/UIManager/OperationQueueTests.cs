using WWFrame.Managers.UIManager;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using WWFrame;

public class OperationQueueTests
{
    [UnityTest]
    public IEnumerator shouldSerializeRegisteredOperationsInOrderForQueue() => UniTask.ToCoroutine(async () =>
    {
        var queue = new OperationQueue();
        var order = new List<int>();

        queue.Enqueue(async ct => { await UniTask.Yield(); order.Add(1); });
        queue.Enqueue(async ct => { order.Add(2); await UniTask.CompletedTask; });

        await UniTask.WaitUntil(() => order.Count == 2);

        Assert.AreEqual(new[] { 1, 2 }, order.ToArray());
    });

    [UnityTest]
    public IEnumerator shouldNotExecutePendingOperationsAfterCancelAndClear() => UniTask.ToCoroutine(async () =>
    {
        var queue = new OperationQueue();
        var ran = false;
        queue.Enqueue(async ct => { await UniTask.Delay(100, cancellationToken: ct); ran = true; });
        queue.CancelAndClear();
        await UniTask.Delay(200);
        Assert.IsFalse(ran);
    });

    [Test]
    public void shouldIgnoreLateFailureFromCanceledOperation()
    {
        var queue = new OperationQueue();
        var transition = new UniTaskCompletionSource();
        var failed = false;
        queue.Enqueue(_ => transition.Task, _ => failed = true);

        queue.CancelAndClear();
        transition.TrySetException(new System.InvalidOperationException("View already destroyed"));

        Assert.IsFalse(failed);
    }
}

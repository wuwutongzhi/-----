using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    internal delegate UniTask OperationQueueWork(CancellationToken cancellationToken);

    internal sealed class OperationQueue
    {
        private bool _processing;
        private CancellationTokenSource _cts = new();
        private readonly Queue<(OperationQueueWork work, Action<Exception> onFailed)> _pending = new();

        public void Enqueue(OperationQueueWork work, Action<Exception> onFailed = null)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            _pending.Enqueue((work, onFailed));

            if (!_processing) ProcessLoopAsync().Forget();
        }

        public async UniTask EnqueueAndWait(Action work)
        {
            var completion = new UniTaskCompletionSource();
            var cancellationToken = _cts.Token;
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            Enqueue(_ =>
            {
                work();
                completion.TrySetResult();
                return UniTask.CompletedTask;
            }, exception => completion.TrySetException(exception));
            await completion.Task;
        }

        private async UniTaskVoid ProcessLoopAsync()
        {
            _processing = true;

            try
            {
                while (_pending.Count > 0)
                {
                    var next = _pending.Dequeue();
                    var cancellationToken = _cts.Token;

                    try 
                    { 
                        await next.work(cancellationToken);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception e)
                    {
                        // Scope 已结束时，转场可能晚一帧才返回，此时 View 已销毁。
                        if (cancellationToken.IsCancellationRequested) continue;
                        next.onFailed?.Invoke(e);
                        Debug.LogException(e);
                    }
                }
            }
            finally 
            { 
                _processing = false; 
            }
        }

        public void CancelAndClear()
        {
            var previous = _cts;
            _pending.Clear();
            _cts = new CancellationTokenSource();
            previous.Cancel();
            previous.Dispose();
        }
    }
}

using System;
using CsAsync;
using CsAsync.Unity;
using UnityEngine;

public sealed class CsAsyncExample : MonoBehaviour
{
    private async void Start()
    {
        using var flow = UnityFlow.For(this);
        var sequence = new Waterfall();
        int score = 0;
        sequence.AddTask((Action<Exception> done) =>
        {
            score = 6 * 7;
            done(null);
        });
        sequence.AddTask(flow.Step(() => gameObject.name = "CsAsync Score " + score));

        try
        {
            await sequence.RunAsync(flow.Token);
        }
        catch (OperationCanceledException) when (flow.Token.IsCancellationRequested) { }
        catch (Exception error) { Debug.LogException(error); }
    }
}

namespace CliClient.UI;

class Loader : IDisposable
{
    private readonly string _text;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _task;
    private volatile bool _stopped = false;
    
    public Loader(string text)
    {
        _text = text;
        _task = Task.Run(Animate, _cts.Token);
    }
    
    private async Task Animate()
    {
        var frames = new[] { "⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏" };
        var i = 0;
        try
        {
            while (!_cts.Token.IsCancellationRequested && !_stopped)
            {
                Console.Write($"\r{frames[i % frames.Length]} {_text}");
                i++;
                await Task.Delay(100, _cts.Token);
            }
            Console.Write($"\r{" ".PadRight(_text.Length + 10)}\r");
        }
        catch (TaskCanceledException)
        {
            Console.Write($"\r{" ".PadRight(_text.Length + 10)}\r");
        }
        catch (Exception) { }
    }
    
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _cts.Cancel();
        try
        {
            _task?.Wait(200);
        }
        catch (AggregateException) { }
    }
    
    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
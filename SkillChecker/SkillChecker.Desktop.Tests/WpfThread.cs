using System.Windows;
using System.Windows.Threading;

namespace SkillChecker.Desktop.Tests
{
    [CollectionDefinition(nameof(WpfThread))]
    public class WpfCollection : ICollectionFixture<WpfThread>
    {
    }

    public sealed class WpfThread : IDisposable
    {
        private readonly Thread _thread;
        private readonly Dispatcher _dispatcher;

        public WpfThread()
        {
            var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
            _thread = new Thread(() =>
            {
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    foreach (var file in new[] { "Dark", "Controls" })
                    {
                        var uri = new Uri("/SkillChecker.Teacher;component/Desktop/" + file + ".xaml", UriKind.Relative);
                        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
                    }
                    ready.SetResult(app.Dispatcher);
                    app.Run();
                }
                catch (Exception ex) when (!ready.Task.IsCompleted)
                {
                    ready.SetException(ex);
                }
            });
            _thread.IsBackground = true;
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            _dispatcher = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        }

        public Task RunAsync(Action action) =>
            _dispatcher.InvokeAsync(action).Task.WaitAsync(TimeSpan.FromSeconds(15));

        public Task RunAsync(Func<Task> action) =>
            _dispatcher.InvokeAsync(action).Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(35));

        public void Dispose()
        {
            _dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
            if (!_thread.Join(TimeSpan.FromSeconds(10)))
                throw new TimeoutException("Поток WPF не завершился.");
        }
    }
}

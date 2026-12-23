using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace BuurmansRgb.UI.Tests;

// WPF elements want a single-threaded apartment, which the threads of the test runner are not. The
// thread is on the desktop of the tests, see TestDesktop.
internal static class Sta
{
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // In this order: a thread in a single-threaded apartment has a hidden window of COM,
                // and a thread with a window cannot go to another desktop.
                TestDesktop.Enter();
                Thread.CurrentThread.SetApartmentState(ApartmentState.Unknown);
                Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                // A dispatcher left running when its thread ends keeps its weak event table, which
                // at process exit asks that thread, gone by then, to clean up and waits for it in
                // vain. With a few hundred UI tests those waits outlast the ten seconds the test
                // runner gives the process to exit.
                Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
            }
        });
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}

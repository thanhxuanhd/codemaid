using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;
using SteveCadwallader.CodeMaid.Helpers;
using System;
using System.Windows.Threading;

namespace SteveCadwallader.CodeMaid.UI
{
    /// <summary>
    /// Runs work later on the UI thread, the way the Visual Studio threading rules recommend.
    /// </summary>
    internal static class UIThreadHelper
    {
        /// <summary>
        /// Queues the specified action on the UI thread at the specified priority, like
        /// <see cref="Dispatcher.BeginInvoke(Delegate, DispatcherPriority, object[])" />, but through the
        /// Visual Studio <see cref="JoinableTaskFactory" /> so it cannot deadlock Visual Studio.
        /// </summary>
        /// <remarks>
        /// The action always runs later (never inline), which callers rely on: for example to
        /// focus a text box only after the mouse click that started editing has been handled.
        /// Exceptions are logged to the CodeMaid output pane and reported to Visual Studio.
        /// </remarks>
        /// <param name="joinableTaskFactory">
        /// The factory to use: the package's when available, otherwise <see cref="ThreadHelper.JoinableTaskFactory" />.
        /// </param>
        /// <param name="dispatcher">The dispatcher of the UI thread.</param>
        /// <param name="priority">The priority to run the action at.</param>
        /// <param name="action">The action to run.</param>
        /// <param name="faultEventName">The name to report a failure under, e.g. "CodeMaid/Spade/JumpToCodeItem".</param>
        internal static void Post(JoinableTaskFactory joinableTaskFactory, Dispatcher dispatcher, DispatcherPriority priority, Action action, string faultEventName)
        {
            if (joinableTaskFactory == null) throw new ArgumentNullException(nameof(joinableTaskFactory));

            var factory = joinableTaskFactory.WithPriority(dispatcher, priority);

            factory.RunAsync(async () =>
            {
                await factory.SwitchToMainThreadAsync(alwaysYield: true);

                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    OutputWindowHelper.ExceptionWriteLine($"Unable to complete '{faultEventName}'", ex);
                    throw;
                }
            }).FileAndForget(faultEventName);
        }
    }
}

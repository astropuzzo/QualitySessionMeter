using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>A button command that works the same in N.I.N.A. 2 and 3. A second click is ignored while the first still runs.</summary>
public sealed class QsmCommand : ICommand {
    private readonly Func<Task> run;
    private bool running;

    public QsmCommand(Action action) : this(() => { action(); return Task.CompletedTask; }) { }
    public QsmCommand(Func<Task> action) => run = action ?? throw new ArgumentNullException(nameof(action));

    public event EventHandler CanExecuteChanged;
    public bool CanExecute(object parameter) => !running;

    public async void Execute(object parameter) {
        if (running) return;
        running = true;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        try { await run(); }
        catch (Exception ex) { NINA.Core.Utility.Logger.Error(ex); }
        finally {
            running = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

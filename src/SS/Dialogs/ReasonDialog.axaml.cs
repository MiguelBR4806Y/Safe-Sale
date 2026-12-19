using Avalonia.Controls;

namespace SS.Dialogs;

public partial class ReasonDialog : Window
{
    public string Reason { get; private set; } = "";

    public ReasonDialog(string prompt)
    {
        InitializeComponent();
        PromptText.Text = prompt;

        ConfirmButton.Click += (_, _) =>
        {
            var text = (ReasonBox.Text ?? "").Trim();
            if (text.Length == 0)
            {
                ErrorText.Text = "Debe indicar un motivo.";
                ErrorText.IsVisible = true;
                return;
            }
            Reason = text;
            Close(true);
        };
        CancelButton.Click += (_, _) => Close(false);
    }
}

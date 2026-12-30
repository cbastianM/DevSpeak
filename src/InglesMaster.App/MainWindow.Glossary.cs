using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using InglesMaster.Core;

namespace InglesMaster.App;

/// <summary>El significado al instante de lo que se pulsa o selecciona en un texto.</summary>
public partial class MainWindow
{
    private GlossaryMatch? _meaning;  // lo que muestra la ficha
    private string _meaningText = ""; // el texto de donde salió

    private void SetUpGlossary()
    {
        // La ficha se cierra al pulsar fuera, con Esc o al mover la ventana o su contenido.
        PreviewMouseDown += (_, _) =>
        {
            if (!MeaningCard.IsMouseOver)
                CloseMeaning();
        };
        PreviewMouseWheel += (_, _) => CloseMeaning();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                CloseMeaning();
        };
        Deactivated += (_, _) => CloseMeaning();
        LocationChanged += (_, _) => CloseMeaning();
        SizeChanged += (_, _) => CloseMeaning();
    }

    private void CloseMeaning() => MeaningPopup.IsOpen = false;

    private void Text_MouseUp(object sender, MouseButtonEventArgs e)
    {
        var box = (TextBox)sender;
        var onText = box.GetCharacterIndexFromPoint(e.GetPosition(box), false) >= 0;

        // Se espera a que el cuadro de texto termine de fijar la selección.
        Dispatcher.BeginInvoke(() =>
        {
            var selected = box.SelectedText.Trim();
            if (selected.Length > 0)
            {
                var start = box.SelectionStart + box.SelectedText.IndexOf(selected, StringComparison.Ordinal);
                LookUp(box.Text, start, selected.Length);
            }
            else if (onText)
            {
                LookUp(box.Text, box.CaretIndex, 0);
            }
        });
    }

    /// <summary>
    /// Con un simple clic solo se abre si hay algo que contar; al seleccionar se abre siempre.
    /// </summary>
    private void LookUp(string text, int start, int length)
    {
        var match = Glossary.Lookup(text, start, length);
        if (match is null || (match.Meaning is null && length == 0))
            return;

        _meaning = match;
        _meaningText = text;

        MeaningTerm.Text = match.Term;
        MeaningKind.Text = match.IsPhrasalVerb ? "PHRASAL VERB" : "";
        MeaningKind.Visibility = match.IsPhrasalVerb ? Visibility.Visible : Visibility.Collapsed;
        MeaningBody.Text = match.Meaning
            ?? "No está en el glosario. Puedes añadirla al repaso y escribir allí su significado.";
        MeaningForm.Text = $"En el texto: «{match.Form}»";
        MeaningForm.Visibility = string.Equals(match.Form, match.Term, StringComparison.OrdinalIgnoreCase)
            ? Visibility.Collapsed
            : Visibility.Visible;
        MeaningNote.Text = "";

        // Cerrar y abrir la coloca donde está ahora el ratón.
        MeaningPopup.IsOpen = false;
        MeaningPopup.IsOpen = true;
    }

    private void MeaningListen_Click(object sender, RoutedEventArgs e)
    {
        if (_meaning is { } match)
            Speak([match.Term], WordSpeed);
    }

    private void MeaningAdd_Click(object sender, RoutedEventArgs e)
    {
        if (_meaning is not { } match)
            return;

        var sentence = Sentences.Split(_meaningText).LastOrDefault(s => s.Start <= match.Start).Text ?? match.Form;
        var added = _deck.AddVocabulary(match.Term, sentence, match.Meaning ?? "", Today, match.Form);

        SaveDeck();
        RefreshReview();
        MeaningNote.Text = added ? "Añadida al repaso." : "Ya estaba en el repaso.";
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using InglesMaster.Core;

namespace InglesMaster.App;

/// <summary>La pestaña de repaso de las palabras falladas.</summary>
public partial class MainWindow
{
    private static readonly string DeckPath = Path.Combine(
        Path.GetDirectoryName(ModelStore.Folder)!, "datos", "repaso.json");

    private readonly ReviewDeck _deck = ReviewDeck.Load(DeckPath);
    private ReviewCard? _practicing; // la tarjeta cuya frase se está leyendo

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private ReviewCard? SelectedCard => ReviewList.SelectedItem as ReviewCard;

    private void RefreshReview()
    {
        var selected = SelectedCard;
        var due = _deck.Due(Today);

        ReviewTab.Header = due.Count == 0 ? "Repasar" : $"Repasar ({due.Count})";
        ReviewList.ItemsSource = due;
        ReviewList.SelectedItem = selected is not null && due.Contains(selected) ? selected : due.FirstOrDefault();
        ShowCard();

        ReviewSummary.Text = _deck.Cards.Count == 0
            ? "Todavía no hay palabras. Las que falles al leer aparecerán aquí."
            : due.Count == 0
                ? $"No toca repasar nada hoy. El próximo repaso es el {_deck.Cards.Min(c => c.Due):d}."
                : $"Para hoy: {due.Count}. Guardadas en total: {_deck.Cards.Count}.";
    }

    private void ShowCard()
    {
        var card = SelectedCard;
        CardPanel.Visibility = card is null ? Visibility.Hidden : Visibility.Visible;
        if (card is null)
            return;

        CardWord.Text = card.Word;
        CardSentence.Text = card.Sentence;
        CardHeard.Text = card.Heard is not null ? $"La última vez se entendió «{card.Heard}»."
            : card.FromPlan ? "Vocabulario del plan."
            : "La última vez no se oyó.";
        CardMeaning.Text = card.Meaning;
    }

    /// <summary>Califica la práctica y guarda los fallos de una lectura. Devuelve el aviso para la pantalla.</summary>
    private string UpdateReview(string text, ReadingResult result)
    {
        var note = "";
        var practiced = _practicing;
        _practicing = null;

        if (practiced is not null)
        {
            if (result.Said(practiced.SpokenForm()))
            {
                practiced.Pass(Today);
                note = $" «{practiced.Word}» bien: vuelve el {practiced.Due:d}.";
            }
            else
            {
                practiced.Fail(Today);
                note = $" «{practiced.Word}» todavía no: sigue en el repaso de hoy.";
            }
        }

        var practicedKeys = Words.Split(practiced?.SpokenForm() ?? "").Select(w => w.Key).ToHashSet();
        var failures = Failures.Find(text, result)
            .Where(f => !practicedKeys.Contains(Words.Normalize(f.Word)))
            .ToList();

        foreach (var failure in failures)
            _deck.AddFailure(failure, Today);

        if (failures.Count > 0)
            note += $" Para repasar: {string.Join(", ", failures.Select(f => f.Word))}.";

        if (practiced is not null || failures.Count > 0)
        {
            SaveDeck();
            RefreshReview();
        }

        return note;
    }

    private void SaveDeck()
    {
        try
        {
            _deck.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"No se pudo guardar el repaso: {ex.Message}", "Repaso",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ReviewList_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowCard();

    private void CardMeaning_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SelectedCard is { } card)
            card.Meaning = CardMeaning.Text;
    }

    private void CardMeaning_LostFocus(object sender, RoutedEventArgs e) => SaveDeck();

    private void CardListenWord_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCard is { } card)
            Speak([card.Word], WordSpeed);
    }

    private void CardListenSentence_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCard is { } card)
            Speak([card.Sentence]);
    }

    private void CardPractice_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCard is not { } card)
            return;

        MainTabs.SelectedIndex = 0;
        if (_busy || _recorder.IsRecording)
        {
            Status.Text = "Termina primero la grabación actual.";
            return;
        }

        SourceText.Text = card.Sentence;
        ClearResult(); // por si la frase ya era el texto actual
        _lesson = null;
        PartNav.Visibility = Visibility.Collapsed;
        LessonTitle.Text = $"Repaso: {card.Word}";
        LessonSubtitle.Text = card.Meaning;
        _practicing = card; // después de cambiar el texto, que anula la práctica anterior
        Status.Text = $"Practica «{card.Word}»: pulsa Grabar y lee la frase.";
    }

    private void CardKnown_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCard is not { } card)
            return;

        card.Pass(Today);
        SaveDeck();
        RefreshReview();
    }

    private void CardRemove_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCard is not { } card)
            return;

        if (_practicing == card)
            _practicing = null;

        _deck.Remove(card);
        SaveDeck();
        RefreshReview();
    }
}
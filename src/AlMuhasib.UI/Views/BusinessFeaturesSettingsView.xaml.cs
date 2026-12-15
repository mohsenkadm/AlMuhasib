using System.Windows;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class BusinessFeaturesSettingsView
{
    public BusinessFeaturesSettingsView() => InitializeComponent();

    private void SelectAdvancedInterface(object sender, RoutedEventArgs e)
    {
        if (DataContext is BusinessFeaturesSettingsViewModel viewModel)
            viewModel.IsSimpleInterface = false;
    }

    private void SelectSimpleInterface(object sender, RoutedEventArgs e)
    {
        if (DataContext is BusinessFeaturesSettingsViewModel viewModel)
            viewModel.IsSimpleInterface = true;
    }

    private void Root_Loaded(object sender, RoutedEventArgs e)
    {
        PageEntranceAnimator.AnimateFadeSlide(HeroHeader, 0, axisY: true, from: 16);
        PageEntranceAnimator.StaggerChildren(
        [
            SectionInterface,
            SectionFont,
            SectionReminders,
            SectionBackup,
            SectionAccounting,
            SectionTemplates,
            SectionSecurity,
            SavePanel
        ], startDelayMs: 80, staggerMs: 80);
    }
}

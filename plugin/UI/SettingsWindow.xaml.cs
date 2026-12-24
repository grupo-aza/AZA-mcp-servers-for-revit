using Newtonsoft.Json;
using revit_mcp_plugin.Configuration;
using revit_mcp_plugin.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace revit_mcp_plugin.UI
{
    /// <summary>
    /// Chooses which commands the AI can use. DialogResult is true when the choice was saved.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private List<CommandSet> _commandSets = new List<CommandSet>();
        private List<CommandConfig> _commands = new List<CommandConfig>();
        private ICollectionView _visibleCommands;

        public SettingsWindow(bool connected)
        {
            AzaTheme.Apply(this);
            InitializeComponent();

            ConnectionIcon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, connected ? "AzaIconSuccess" : "AzaIconInfo");
            ConnectionText.Text = connected ? "Conectado" : "Desconectado";

            LoadCommands();
        }

        private void LoadCommands()
        {
            try
            {
                _commandSets = CommandCatalog.Load();
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // Saving now would overwrite a configuration that could not be read.
                SaveButton.IsEnabled = false;
                ShowError("Não foi possível ler os comandos. Abra a pasta de comandos e confira os arquivos commandRegistry.json e command.json. Detalhe: " + ex.Message);
            }

            _commands = _commandSets.SelectMany(set => set.Commands).ToList();
            _visibleCommands = CollectionViewSource.GetDefaultView(_commands);
            _visibleCommands.Filter = MatchesSearch;
            CommandList.ItemsSource = _visibleCommands;

            UpdateEmptyText();
            UpdateCount();
        }

        private bool MatchesSearch(object item)
        {
            var command = (CommandConfig)item;
            string search = SearchBox.Text.Trim();
            return Contains(command.Description, search) || Contains(command.CommandName, search);
        }

        private static bool Contains(string text, string search)
        {
            // Ignores case and accents, so "nivel" finds "níveis".
            return System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                text ?? "", search,
                System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _visibleCommands?.Refresh();
            UpdateEmptyText();
        }

        private void EnableAll_Click(object sender, RoutedEventArgs e) => SetVisibleCommands(true);

        private void DisableAll_Click(object sender, RoutedEventArgs e) => SetVisibleCommands(false);

        private void SetVisibleCommands(bool enabled)
        {
            foreach (CommandConfig command in _visibleCommands)
            {
                command.Enabled = enabled;
            }

            _visibleCommands.Refresh();
            UpdateCount();
        }

        private void Command_Changed(object sender, RoutedEventArgs e) => UpdateCount();

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CommandCatalog.Save(_commandSets);
                DialogResult = true;
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                ShowError("Não foi possível salvar. Confira se você pode gravar na pasta de comandos. " + ex.Message);
            }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            Process.Start("explorer.exe", $"\"{PathManager.GetCommandsDirectoryPath()}\"");
        }

        private void UpdateEmptyText()
        {
            if (_visibleCommands == null) return;

            EmptyText.Visibility = _visibleCommands.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = _commands.Count == 0
                ? "Nenhum comando foi encontrado. Reinstale o AZAMCP com a pasta Commands completa."
                : "Nenhum comando corresponde à busca.";
        }

        private void UpdateCount()
        {
            CountText.Text = $"{_commands.Count(c => c.Enabled)} de {_commands.Count} ativos";
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorPanel.Visibility = Visibility.Visible;
        }

        private static bool IsFileProblem(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is JsonException;
        }
    }
}

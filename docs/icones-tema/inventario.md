# Inventário estático para a auditoria de tema

Busca por literais de chaves e referências tipadas. A lista inclui arquivos XAML e pontos de diálogos, menus e tooltips em código. Uma célula vazia indica que a busca não encontrou referência direta. Resoluções por aliases, valores dinâmicos, templates e consumo transitivo precisam de inspeção em execução.

| Arquivo | Chaves diretas encontradas |
|---|---|
| App.xaml |  |
| Assets/elevation-settings.json | action.apps, action.delete, action.refresh, action.settings |
| Assets/main-shell.json | action.archive-multiple, action.box, action.collections, action.dismiss, action.history, action.info, action.more, action.office-apps, action.open-folder, action.search, action.settings, action.sync |
| Controls/AppDetailsOverlay.xaml | action.apps, action.box, action.chevron-down, action.chevron-left, action.chevron-right, action.code, action.copy, action.delete, action.dismiss, action.folder, action.settings |
| Controls/AppDetailsOverlay.xaml.cs |  |
| Controls/DiscoverShowcase.xaml | action.apps, action.chevron-left, action.chevron-right, action.pause |
| Controls/DiscoverShowcase.xaml.cs | action.apps, action.chevron-left, action.chevron-right, action.code, action.download, action.info, action.link, action.pause, action.settings, action.shield, action.tag, status.play |
| Controls/InstallAction.cs | action.download, status.success |
| Controls/ManagerLogViewer.xaml |  |
| Controls/NoticeBar.xaml |  |
| Controls/OperationOutputDialog.cs |  |
| Controls/OperationsQueuePanel.xaml | action.apps, action.chevron-down, action.chevron-up |
| Controls/OperationsQueuePanel.xaml.cs |  |
| Controls/PackageScreen.xaml | action.apps-list, action.filter, action.grid, action.list, action.more, action.refresh |
| Controls/PackageScreen.xaml.cs |  |
| Controls/PackageScreenRowView.cs | action.apps, status.neutral |
| Controls/SettingsNavigationCard.xaml | action.chevron-right |
| Controls/UpdatesDialogs.xaml | action.dismiss, action.undo |
| MainWindow.xaml | action.dismiss, action.more, action.search |
| MainWindow.xaml.cs |  |
| Services/ContentDialogCoordinator.cs |  |
| Services/PresentationService.cs |  |
| Services/ToastMessageService.cs | action.info, status.error, status.success, status.warning |
| Styles/AppDetails.xaml |  |
| Styles/Icons.xaml |  |
| Styles/InstalledPackages.xaml |  |
| Styles/NavigationViewBackgrounds.xaml |  |
| Styles/Office.xaml |  |
| Styles/OperationsQueue.xaml |  |
| Styles/PackageManagers.xaml |  |
| Styles/Settings.xaml |  |
| Styles/Shell.xaml |  |
| Styles/Storefront.xaml |  |
| Styles/Updates.xaml | action.chevron-down |
| ViewModels/NoticeOption.cs | action.info, status.error, status.success, status.warning |
| ViewModels/OperationHistoryViewModel.cs | action.code, action.delete, action.download, action.sync, status.error, status.success |
| ViewModels/PackageManagerRowViewModel.cs | action.box |
| Views/AboutDialogRenderer.cs | action.dismiss, status.warning |
| Views/AccountSyncPage.xaml | action.clipboard, action.cloud, action.dismiss, action.history, action.link, action.person, action.sync |
| Views/CollectionsPage.xaml |  |
| Views/CollectionsPage.xaml.cs |  |
| Views/HomePage.xaml |  |
| Views/InstalledPackagesPage.xaml |  |
| Views/InstalledPackagesPage.xaml.cs |  |
| Views/OfficePage.xaml |  |
| Views/OfficePreferencesPage.xaml | action.settings |
| Views/OperationHistoryPage.xaml | action.delete, action.dismiss, action.document-search, action.history, action.refresh, action.undo |
| Views/PackageManagersPage.xaml | action.chevron-left, action.chevron-right, action.clipboard, action.delete, action.list, action.refresh |
| Views/PackageManagersPage.xaml.cs |  |
| Views/ProvisioningPage.xaml | action.add, action.alert, action.clock, action.cloud, action.export, action.folder, action.link, action.paint, action.pause, action.person, action.search, action.settings, status.neutral, status.success |
| Views/SettingsPage.xaml | action.alert, action.chevron-left, action.chevron-right, action.clock, action.code, action.database, action.paint, action.refresh, action.save, action.settings, action.shield |
| Views/SettingsPage.xaml.cs |  |
| Views/UpdatesPage.xaml |  |

Chaves sem referência direta detectada: 
action.desktop, action.document, action.ignore, action.import, action.other, action.repeat, action.select-all, action.terminal, status.prohibited, status.sync
.

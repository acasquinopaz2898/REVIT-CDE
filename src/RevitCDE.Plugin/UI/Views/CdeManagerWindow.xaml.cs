using System.Windows;
using Autodesk.Revit.UI;
using RevitCDE.Plugin.Services;
using RevitCDE.Plugin.UI.ViewModels;

namespace RevitCDE.Plugin.UI.Views
{
    public partial class CdeManagerWindow : Window
    {
        public CdeManagerViewModel ViewModel { get; }

        public CdeManagerWindow(UIApplication uiapp, RevitExternalEventDispatcher? dispatcher = null)
        {
            InitializeComponent();
            ViewModel = new CdeManagerViewModel(uiapp, dispatcher);
            DataContext = ViewModel;

            // Al activar o restaurar la ventana, refrescar el modelo activo en Revit
            this.Activated += async (s, e) =>
            {
                await ViewModel.RefreshActiveDocumentInfoAsync();
            };
        }
    }
}

using System.Collections.ObjectModel;

// Collections defined in the plain net10.0 Core library cross the WinRT ABI (ItemsSource) but the
// CsWinRT generator never sees them there; without this, trimmed/AOT builds throw NullReferenceException
// in WinRT.TypeExtensions.GetAbiToProjectionVftblPtr when the list binds.
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(ObservableCollection<string>))]
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(string[]))]

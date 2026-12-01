using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class SegmentedControlPageViewModel : BaseViewModel
{
	static readonly string[] weekDays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

	public ObservableCollection<string> Days { get; } = ["Mon", "Tue", "Wed"];

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(SelectedDay))]
	public partial int SelectedDayIndex { get; set; } = 0;

	public string SelectedDay => SelectedDayIndex >= 0 && SelectedDayIndex < Days.Count ? Days[SelectedDayIndex] : "None";

	[RelayCommand]
	void AddDay()
	{
		if (Days.Count < weekDays.Length)
		{
			Days.Add(weekDays[Days.Count]);
		}
	}

	[RelayCommand]
	void RemoveDay()
	{
		if (Days.Count > 0)
		{
			Days.RemoveAt(Days.Count - 1);
			OnPropertyChanged(nameof(SelectedDay));
		}
	}

	[RelayCommand]
	void ClearSelection() => SelectedDayIndex = -1;
}

using System.Collections.Generic;
using System.Linq;
using Model;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MapEnhancer;

internal class DropdownClickHandler : MonoBehaviour, IPointerDownHandler, IEventSystemHandler
{
	public List<Car> cars = new List<Car>();

	private TMP_Dropdown? dropdown;

	public void Awake()
	{
		dropdown = GetComponent<TMP_Dropdown>();
	}

	public void OnPointerDown(PointerEventData eventData)
	{
		if (dropdown == null || dropdown.IsExpanded)
		{
			return;
		}
		dropdown.ClearOptions();
		cars = (from car in TrainController.Shared.Cars
			where car.IsLocomotive
			orderby car.Ident.RoadNumber.Length, car.Ident.RoadNumber
			select car).ToList();
		dropdown.AddOptions(cars.Select((Car car) =>
		{
			if (string.IsNullOrEmpty(car.DefinitionInfo.Metadata.Name))
			{
				return "";
			}
			string[] array = car.DefinitionInfo.Metadata.Name.Split();
			string text = ((array[0] == "EMD") ? array[1] : array[0]);
			string text2 = ((car.DisplayName.Length > 9) ? "" : ("(" + text + ")"));
			return car.DisplayName + "<pos=70%>" + text2;
		}).Prepend("Locomotive...").ToList());
	}
}

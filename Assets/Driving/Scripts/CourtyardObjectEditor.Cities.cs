using System;
using System.IO;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        internal static CourtyardObjectEditor CityDialog { get; private set; }
        internal CityLibrary library { get; private set; }
        // Bound for the scene's lifetime, even during OnDisable after a switch.
        string cityId;
        internal string CityFileSuffix => string.IsNullOrEmpty(cityId) || cityId == CityLibrary.Original ? "" : "-" + cityId;
        bool cityReadFailed, cityWriteFailed;
        CityLibrary.Entry chosenCity;
        Vector2 cityScroll;
        enum CityAction { Browse, Create, Rename, Delete }
        CityAction cityAction;
        string cityName, cityError;
        bool focusCityName;

        internal static string EmptyCity() => JsonUtility.ToJson(new Layout
        {
            format = YardFormat, version = 2,
            streets = new Streets.StreetPlan { cover = Streets.Cover.Packed }
        });

        void BindCity()
        {
            library = new CityLibrary(YardKey, Path.Combine(Application.persistentDataPath, "Cities"));
            if (YardKey == LiveYardKey && Application.platform is RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer)
                InstallMacCity(library);
            cityId = library.Active;
        }

        internal static void InstallMacCity(CityLibrary cities)
        {
            if (cities.MacCityImported) return;
            try
            {
                var snapshot = Resources.Load<TextAsset>("MacCity");
                if (!snapshot) throw new InvalidDataException("Нет файла MacCity.json");
                string json = snapshot.text;
                if (ReadYard(json) == null) throw new InvalidDataException("Пустая карта");
                cities.ImportMacCity(json);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException)
            {
                Debug.LogWarning("Не удалось добавить город с Mac: " + e.Message);
            }
        }

        Layout LoadCity()
        {
            BindCity();
            var saved = ReadYard(library.Read(cityId, YardKey == LiveYardKey));
            if (saved == null && cityId != CityLibrary.Original) throw new ArgumentException("Пустой файл города");
            return saved;
        }

        internal void ShowCities()
        {
            if (library == null) return;
            ChooseTool(Tool.Select);
            CityDialog = this;
            chosenCity = library.Find(cityId);
            cityScroll = Vector2.zero;
            SetCityAction(CityAction.Browse);
        }

        void SetCityAction(CityAction action)
        {
            GUI.FocusControl(null);
            cityAction = action;
            cityName = action == CityAction.Rename ? chosenCity.name : "";
            focusCityName = action is CityAction.Create or CityAction.Rename;
            cityError = null;
        }

        internal void OpenCity(string id)
        {
            var modes = FindFirstObjectByType<SceneModeSwitch>();
            if (!modes || modes.IsLoading) throw new ArgumentException("Дождись завершения загрузки");
            if (ReadYard(library.Read(id, YardKey == LiveYardKey)) == null)
                throw new ArgumentException("Пустой файл города");
            if (!cityReadFailed) Save();
            if (cityWriteFailed) throw new IOException("Не удалось сохранить текущий город");
            library.Select(id);
            CityDialog = null;
            modes.ChangeCity();
        }

        internal void DrawCities()
        {
            using var buttons = FlatButtons.Use();
            GUI.depth = -2000;
            var evt = Event.current;
            bool escape = evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape;
            bool submit = evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Return;
            if (escape || submit) evt.Use();
            var color = GUI.color;
            GUI.color = new Color(0, 0, 0, .6f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            float w = Mathf.Min(510, Screen.width - 16), h = Mathf.Min(438, Screen.height - 16);
            var area = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            GUI.color = new Color(.09f, .12f, .16f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.BeginGroup(area);
            try
            {
                GUI.Label(new Rect(16, 10, w - 120, 26), "Города   /   " + library.Find(cityId).name);
                if (GUI.Button(new Rect(w - 96, 9, 80, 26), "Закрыть") || escape && cityAction == CityAction.Browse)
                    CityDialog = null;
                if (cityAction == CityAction.Browse)
                {
                    float height = h - 212;
                    cityScroll = GUI.BeginScrollView(new Rect(16, 46, w - 32, height), cityScroll,
                        new Rect(0, 0, w - 52, library.Cities.Count * 34));
                    int row = 0;
                    foreach (var city in library.Cities)
                    {
                        var rect = new Rect(0, row++ * 34, w - 52, 30);
                        if (SceneModeSwitch.CityToolbar.TextButton(rect, city.name + (city.id == cityId ? "   ·   открыт" : ""), city == chosenCity))
                        {
                            chosenCity = city;
                            cityError = null;
                        }
                    }
                    GUI.EndScrollView();
                    float step = (w - 26) / 3;
                    Rect Button(int i) => new(16 + i * step, h - 126, step - 6, 30);
                    GUI.enabled = chosenCity.id != cityId;
                    if (GUI.Button(Button(0), "Открыть")) OpenCity(chosenCity.id);
                    if (GUI.Button(Button(2), "Удалить")) SetCityAction(CityAction.Delete);
                    GUI.enabled = true;
                    if (GUI.Button(Button(1), "Переименовать")) SetCityAction(CityAction.Rename);
                    if (GUI.Button(new Rect(16, h - 88, w - 32, 32), "+  Создать пустой город")) SetCityAction(CityAction.Create);
                    if (GUI.Button(new Rect(16, h - 44, step - 6, 26), "Импорт JSON")) { CityDialog = null; ImportLayout(); }
                    if (GUI.Button(new Rect(16 + step, h - 44, step - 6, 26), "Экспорт JSON")) { CityDialog = null; ExportLayout(); }
                    GUI.Label(new Rect(16 + 2 * step, h - 44, step - 6, 26), "Текущий город");
                }
                else
                {
                    bool deleting = cityAction == CityAction.Delete;
                    GUI.Label(new Rect(16, 62, w - 32, 46), deleting ? $"Удалить город «{chosenCity.name}» и его сохранение?"
                        : cityAction == CityAction.Create ? "Название нового города" : "Новое название");
                    if (!deleting)
                    {
                        GUI.SetNextControlName("City name");
                        cityName = GUI.TextField(new Rect(16, 110, w - 32, 32), cityName, 36);
                        if (focusCityName && evt.type == EventType.Repaint) { GUI.FocusControl("City name"); focusCityName = false; }
                    }
                    if (GUI.Button(new Rect(16, 160, 160, 32), "Отмена") || escape) SetCityAction(CityAction.Browse);
                    else if (GUI.Button(new Rect(w - 200, 160, 184, 32), deleting ? "Удалить город" :
                        cityAction == CityAction.Create ? "Создать и открыть" : "Переименовать") || submit && !deleting)
                    {
                        if (deleting) { library.Delete(chosenCity); chosenCity = library.Find(cityId); }
                        else if (cityAction == CityAction.Rename) library.Rename(chosenCity, cityName);
                        else
                        {
                            chosenCity = library.Create(cityName);
                            SetCityAction(CityAction.Browse);
                            OpenCity(chosenCity.id);
                        }
                        SetCityAction(CityAction.Browse);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlayerPrefsException)
            {
                cityError = e is ArgumentException ? e.Message : "Ошибка чтения или записи города";
                Debug.LogWarning(e.Message);
            }
            finally
            {
                GUI.enabled = true;
                if (cityError != null) GUI.Label(new Rect(16, h - 162, w - 32, 32), cityError, GUI.skin.box);
                else if (cityAction == CityAction.Browse && chosenCity.id == cityId)
                    GUI.Label(new Rect(16, h - 162, w - 32, 26), "Чтобы удалить этот город, сначала открой другой.");
                GUI.EndGroup();
            }
            if (evt.isKey || evt.isMouse || evt.type == EventType.ScrollWheel) evt.Use();
        }
    }
}

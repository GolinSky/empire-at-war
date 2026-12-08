using System;
using System.IO;
using UnityEngine;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>Stores the center nebula bag in its own JSON file. Writes replace the file atomically.</summary>
    public sealed class JsonCenterNebulaBagRepository : ICenterNebulaBagStore
    {
        private const string FILE_NAME = "center_nebula_bag.json";
        private const string TEMP_SUFFIX = ".tmp";

        private readonly string _path;
        private CenterNebulaBag _bag;

        /// <param name="directory">Folder that holds the file, e.g. <c>Application.persistentDataPath</c>.</param>
        public JsonCenterNebulaBagRepository(string directory)
        {
            _path = Path.Combine(directory, FILE_NAME);
        }

        public CenterNebulaBag Load()
        {
            if (_bag == null) _bag = Read();
            return _bag;
        }

        public void Save(CenterNebulaBag bag)
        {
            string tempPath = _path + TEMP_SUFFIX;
            File.WriteAllText(tempPath, JsonUtility.ToJson(bag));
            if (File.Exists(_path)) File.Replace(tempPath, _path, null);
            else File.Move(tempPath, _path);
        }

        private CenterNebulaBag Read()
        {
            if (!File.Exists(_path)) return new CenterNebulaBag();
            try
            {
                return JsonUtility.FromJson<CenterNebulaBag>(File.ReadAllText(_path)) ?? new CenterNebulaBag();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IOException ||
                                              exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Center nebula bag file '{_path}' is unreadable; a fresh bag starts: {exception.Message}");
                return new CenterNebulaBag();
            }
        }
    }
}

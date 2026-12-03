using System;
using UnityEngine;
[Serializable]
public sealed class JourneyChestQuestionBank
{
    [Serializable] public sealed class Translation { public string question; public string[] options; }
    [Serializable] public sealed class Question
    {
        public int id, correctIndex;
        public Translation fa, en, ar;
        public Translation Localized => JourneyLocalization.Language == 1 ? en : JourneyLocalization.Language == 2 ? ar : fa;
    }
    public Question[] questions;
    public static bool TryLoad(TextAsset source, out JourneyChestQuestionBank bank)
    {
        bank = null;
        try
        {
            bank = JsonUtility.FromJson<JourneyChestQuestionBank>(source.text);
            if (bank == null || bank.questions == null || bank.questions.Length != 100) throw new Exception("Expected 100 questions.");
            for (int i = 0; i < 100; i++)
            {
                var q = bank.questions[i];
                if (q == null || q.id != i + 1 || q.correctIndex < 0 || q.correctIndex > 3) throw new Exception("Invalid question " + (i + 1));
                foreach (var t in new[] { q.fa, q.en, q.ar })
                    if (t == null || string.IsNullOrWhiteSpace(t.question) || t.options == null || t.options.Length != 4 ||
                        Array.Exists(t.options, string.IsNullOrWhiteSpace)) throw new Exception("Missing translation for question " + q.id);
            }
            return true;
        }
        catch (Exception e) { Debug.LogError("Question Chest: " + e.Message, source); bank = null; return false; }
    }
}

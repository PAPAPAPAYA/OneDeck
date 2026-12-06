using UnityEngine;

namespace DefaultNamespace.Effects
{
    public class AddTextEffect : EffectScript
    {
        [Tooltip("Text content to add to the combat log")]
        [TextArea(3, 10)]
        public string textToAdd = "";


        public void AddText()
        {
            if (string.IsNullOrEmpty(textToAdd))
                return;
                
            AppendLog(textToAdd);
        }
        
        public void AddTextWithCardPrefix()
        {
            if (string.IsNullOrEmpty(textToAdd))
                return;

            string myColor = GetMyCardOwnerColor();
            AppendLog($"// [<color={myColor}>" + myCard.name + $"</color>] {textToAdd}");
        }
        
        public void AddTextDynamic(string dynamicText)
        {
            if (string.IsNullOrEmpty(dynamicText))
                return;
                
            AppendLog(dynamicText);
        }
    }
}

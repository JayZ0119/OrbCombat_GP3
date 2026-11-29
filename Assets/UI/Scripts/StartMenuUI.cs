using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrbCombat
{
    public class StartMenuUI : MonoBehaviour
    {
        public void StartGame()
        {
            SceneManager.LoadScene("Level01_HROffice");
        }

        public void QuitGame()
        {
            Application.Quit();
        }
    }
}
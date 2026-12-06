using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Red de seguridad del cursor / crosshair del jugador local.
///
/// El crosshair (PlayerCrosshair) se oculta cuando el cursor NO esta bloqueado o el input esta
/// bloqueado. Si algo deja el cursor liberado sin que haya ningun menu abierto (Esc, perder el foco,
/// hacer click en otra ventana del editor, un menu que cierra sin re-bloquearlo), el crosshair
/// desaparece y no vuelve nunca.
///
/// Este script:
///  1) Si el cursor esta liberado y NO hay ningun menu abierto (input sin bloquear), un click
///     del mouse lo vuelve a capturar y el crosshair reaparece.
///  2) Loguea cada cambio de estado (cursor / input) para saber POR QUE se oculto el crosshair.
///
/// Se crea solo al iniciar el juego: no hay que ponerlo en ninguna escena ni prefab.
/// No depende de ningun otro script nuevo.
/// </summary>
public class CursorGuard : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<CursorGuard>() != null)
            return;

        GameObject go = new GameObject("CursorGuard");
        DontDestroyOnLoad(go);
        go.AddComponent<CursorGuard>();
    }

    private PlayerInputController input;
    private bool? lastLocked;
    private bool? lastBlocked;

    private void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;

        if (nm == null ||
            !nm.IsListening ||
            nm.LocalClient == null ||
            nm.LocalClient.PlayerObject == null)
        {
            input = null;
            lastLocked = null;
            lastBlocked = null;
            return;
        }

        if (input == null)
            input = nm.LocalClient.PlayerObject.GetComponent<PlayerInputController>();

        if (input == null)
            return;

        bool locked = Cursor.lockState == CursorLockMode.Locked;
        bool blocked = input.IsInputBlocked;

        // El crosshair solo se ve con el cursor bloqueado Y el input libre.
        if (lastLocked != locked || lastBlocked != blocked)
        {
            lastLocked = locked;
            lastBlocked = blocked;

            Debug.Log(
                $"[CursorGuard] cursor {(locked ? "BLOQUEADO" : "LIBRE (lockState=" + Cursor.lockState + ")")} | " +
                $"input {(blocked ? "BLOQUEADO" : "libre")} -> " +
                $"crosshair {(locked && !blocked ? "VISIBLE" : "OCULTO")}");
        }

        // Cursor suelto y ningun menu abierto: un click lo recupera.
        if (!locked &&
            !blocked &&
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            Debug.Log("[CursorGuard] Cursor recapturado con un click (el crosshair vuelve).");
        }
    }
}

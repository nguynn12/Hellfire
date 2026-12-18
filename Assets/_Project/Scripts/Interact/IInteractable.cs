// Script: IInteractable.cs
// Mục đích: Giao diện chuẩn cho mọi vật thể tương tác bằng tâm ngắm FPS Raycast (Bàn Cường Hóa, Tế Đàn, v.v.).
// Môi trường thực thi: Client (quét tâm ngắm từ Local Player và kích hoạt tương tác Offline/LAN).

using UnityEngine;

namespace Hellfire.Interact
{
    public interface IInteractable
    {
        /// <summary>
        /// Trả về chuỗi gợi ý tương tác hiển thị trên HUD khi tâm ngắm trỏ trúng (nên trả về hằng/chuỗi cache để Zero-GC).
        /// </summary>
        string GetInteractPrompt();

        /// <summary>
        /// Kiểm tra người chơi có thể tương tác với vật thể ở thời điểm hiện tại hay không.
        /// </summary>
        bool CanInteract(GameObject interactor);

        /// <summary>
        /// Thực thi hành động tương tác khi người chơi nhấn phím tương tác.
        /// </summary>
        void Interact(GameObject interactor);
    }
}

# TailRemote Manager & Host (Windows)

Bộ công cụ điều khiển máy tính từ xa **siêu nhẹ, không cần app Viewer** dựa trên **TailRemote** (WebRTC P2P qua Tailscale / LAN) kết hợp với **TailRemoteManager** — giao diện quản lý tập trung nhiều máy theo phong cách **RDCMan** (cây thư mục + nhiều Tab + Xem thu nhỏ).

---

## 1. Cấu trúc thư mục

| Thành phần | Mô tả |
| :--- | :--- |
| `TailRemoteManager.exe` | Ứng dụng quản lý nhiều máy TailRemote (cây thư mục, nhúng nhiều Tab, Thumbnail View) |
| `TailRemoteManager.cs` | Mã nguồn C# WinForms của `TailRemoteManager.exe` |
| `tailremote_servers.json` | File lưu danh sách nhóm & máy (tự động tạo/cập nhật khi dùng) |
| `run.bat` | Script 1-click khởi động TailRemote Host trên máy và hiển thị link truy cập |
| `autostart_windows.bat` | Script bật/tắt tự động khởi động TailRemote Host cùng Windows |
| `tailremote-main/` | Mã nguồn gốc dự án [TailRemote](https://github.com/LewisOrton/tailremote) (Host Windows/macOS/Linux + TailRTC + Web Viewer) |

---

## 2. Yêu cầu trước khi sử dụng

1. **Tailscale** đã cài và đăng nhập cùng một tài khoản trên máy cần điều khiển (Host) và máy/điện thoại dùng để điều khiển.
2. Trong [Tailscale Admin Console (DNS)](https://login.tailscale.com/admin/dns), bật:
   - **MagicDNS**
   - **HTTPS Certificates**
   *(Nếu chỉ dùng trong mạng LAN / VPN nội bộ không cần HTTPS Tailscale, có thể bật chế độ Direct bằng `tailremote.com direct on`.)*
3. Trên máy chạy `TailRemoteManager.exe`: có sẵn **Microsoft Edge**, **Google Chrome**, hoặc **Cốc Cốc**.

---

## 3. Hướng dẫn sử dụng nhanh

### A. Trên máy cần được điều khiển (Host)
1. **Khởi động 1-click:** Double-click `run.bat`.
   - Cửa sổ dòng lệnh sẽ khởi động `TailRemote.exe` (từ thư mục build `C:\Users\PC\AppData\Local\TailRemoteBuild\build-x64\Release\`) và in ra link truy cập dạng:
     ```text
     https://<tên-máy>.<tailnet>.ts.net:7443
     ```
   - Nếu **Windows Defender Firewall** hiện thông báo hỏi quyền mạng, bấm **Allow (Cho phép)** (hoặc chạy `run.bat` bằng *Run as administrator* lần đầu để mở cổng UDP cho WebRTC).
2. **Tự động chạy cùng Windows (tùy chọn):**
   - Double-click `autostart_windows.bat` -> chọn `1` để bật tự chạy khi đăng nhập Windows (hoặc `2` để tắt).

### B. Điều khiển từ PC khác (Quản lý nhiều máy bằng `TailRemoteManager.exe`)
1. Mở `TailRemoteManager.exe`.
2. Bấm **`🔄 Đồng bộ Tailscale`** trên thanh công cụ để tự động quét toàn bộ máy Windows/macOS/Linux trong tài khoản Tailscale của bạn.
3. **Thao tác:**
   - **Double-click** vào một máy bên trái để mở giao diện điều khiển thành **1 Tab** bên phải.
   - Bấm vào **`Tất cả máy - Nhóm tổng`** (hoặc bất kỳ **Nhóm** nào) để mở tab **`👁 Xem thu nhỏ`** (Thumbnail View) theo dõi màn hình các máy đang mở.
   - Chuột phải lên Tab để *Kết nối lại*, *Tách ra cửa sổ rời*, *Mở bằng trình duyệt ngoài* hoặc *Đóng Tab*.
   - Nhấn **`F9`** để ẩn/hiện nhanh danh sách cây thư mục bên trái.

### C. Điều khiển từ Điện thoại / iPad
1. Mở app **Tailscale** trên điện thoại và bật kết nối VPN (cùng tài khoản với PC).
2. Mở **Safari / Chrome** trên điện thoại, truy cập đúng link `https://<tên-máy>.<tailnet>.ts.net:7443`.
3. Giao diện web tự động bật bộ điều khiển cảm ứng: con trỏ chuột ảo, chuột trái/phải, kéo-thả 1 tay, phóng to/thu nhỏ, bàn phím ảo kèm phím `Ctrl / Win / Alt / Shift`, đổi màn hình và gửi/nhận file.

---

## 4. Biên dịch lại từ mã nguồn (Nếu cần)

### Biên dịch lại `TailRemoteManager.exe` (C# .NET Framework 4.x)
```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:"TailRemoteManager.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll "TailRemoteManager.cs"
```

### Biên dịch lại TailRemote Host (`tailremote-main/windows`)
Yêu cầu **CMake 3.24+** và **Visual Studio 2022 C++ Build Tools** (kèm Windows 10/11 SDK):
```powershell
powershell -ExecutionPolicy Bypass -File ".\tailremote-main\windows\build.ps1" -Architecture x64
```
File sau khi build nằm tại `%LOCALAPPDATA%\TailRemoteBuild\build-x64\Release\`.

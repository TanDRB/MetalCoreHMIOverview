# MetalCoreHMIOverview

Màn hình HMI (ASP.NET Core 8) hiển thị dữ liệu 8 máy CTL Metalcore theo thời gian thực từ Kepware (OPC UA) và lưu lịch sử vào SQL Server.

## Trang

| Địa chỉ | Nội dung |
|---|---|
| `/` | Metalcore HMI Overview: nhiệt độ 8 máy |
| `/Home/Viscosity` | Độ nhớt hai công đoạn của 8 máy |
| `/Home/Machine/1` ... `/8` | Chi tiết từng máy sơn |
| `/api/tags/status` | Trạng thái kết nối OPC UA |

## Chạy trên máy mới

1. Cài .NET 8 SDK và SQL Server (hoặc SQL Server Express).
2. `dotnet restore`
3. Sửa `opcua.json` nếu địa chỉ Kepware khác (`OpcUa:EndpointUrl`).
4. Tạo `appsettings.Local.json` (không đưa lên git) để đặt chuỗi kết nối SQL Server:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=TEN_MAY\\SQLEXPRESS;Database=MetaCoreHMI;User Id=sa;Password=MAT_KHAU;TrustServerCertificate=True;Encrypt=False"
  }
}
```

5. `dotnet run`

Lần chạy đầu app tự tạo database `MetaCoreHMI` và danh sách tag. Nếu không kết nối được SQL Server, app vẫn chạy bằng danh sách tag mặc định nhưng không lưu lịch sử.

## Cấu hình

- `opcua.json`: kết nối Kepware, chu kỳ đọc, chu kỳ cập nhật giao diện, lưu lịch sử.
- `appsettings.json`: log và chuỗi kết nối SQL mặc định.
- `appsettings.Local.json`: cấu hình riêng của từng máy, ghi đè các file trên.
- Biến môi trường và tham số dòng lệnh có độ ưu tiên cao nhất.

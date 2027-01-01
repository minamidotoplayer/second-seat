// Keys used by the dashboard and its service client. The caption doubles as
// the single-instance window lookup, so retain every supported spelling.
static partial class L10n
{
    internal static readonly string[] ControlTitles = {
        "Second Seat  /  Control", "Second Seat  /  Управление", "Second Seat  /  控制"
    };

    static void AddControl()
    {
        Add(ControlTitles[0],ControlTitles[1],ControlTitles[2]);

        // Status and output
        Add("Seat 2 is live","Место 2 работает","席位 2 运行中");
        Add("Opening seat 2","Открываем место 2","正在开启席位 2");
        Add("Closing seat 2","Закрываем место 2","正在关闭席位 2");
        Add("Ready to open","Всё готово к запуску","准备就绪");
        Add("Service stopped","Служба остановлена","服务已停止");
        Add("Seat needs attention","Проверьте место 2","请检查席位 2");
        Add("Service unavailable","Служба недоступна","服务不可用");
        Add("Connecting","Подключение","正在连接");
        Add("Viewer output","На экране","输出帧率");
        Add("No display","Нет монитора","未选择显示器");
        Add("Windows desktop","Рабочий стол Windows","Windows 桌面");

        // Shared actions use the same translations as the tray.
        Add("Cancel opening","Отменить запуск","取消开启");
        Add("Closing…","Завершение…","正在关闭…");
        Add("Unavailable","Недоступно","不可用");
        Add("Connecting…","Подключение…","正在连接…");
        Add("Start desktop","Открыть рабочий стол","启动桌面");
        Add("Resume services","Возобновить службы","恢复服务");
        Add("Stop service now","Остановить сейчас","立即停止服务");
        Add("Sign out and close","Выйти и закрыть","注销并关闭");
        Add("Go back","Назад","返回");

        // Dashboard summary
        Add("Main mouse & keyboard","Общие мышь и клавиатура","共用主机键鼠");
        Add("Reduced RDP CPU","Экономия CPU для RDP","降低 RDP 的 CPU 占用");
        Add("{0} startup app","Программ в автозапуске  ·  {0}","启动应用  ·  {0}");
        Add("{0} startup apps","Программ в автозапуске  ·  {0}","启动应用  ·  {0}");
        Add("Checking service","Проверяем службу","正在检查服务");
        Add("Service running","Служба работает","服务运行中");
        Add("Starts with Windows","Автозапуск","随 Windows 启动");
        Add("Manual start","Ручной запуск","手动启动");

        // Notifications, confirmations and errors stay visible during a language change.
        Add("Saved. Changes apply when you next open the seat.",
            "Сохранено. Изменения вступят в силу при следующем запуске места.",
            "已保存。下次开启席位时更改将生效。");
        Add("The service will release connected USB devices. You can start it here again.",
            "Служба вернёт подключённые USB-устройства основному месту. Снова запустить службу можно здесь.",
            "服务将释放已连接的 USB 设备。你可以在此重新启动服务。");
        Add("Closing signs out the second user. Save any open work first.",
            "Сеанс второго пользователя в Windows завершится. Сначала сохраните все открытые файлы.",
            "关闭席位会注销第二位用户的 Windows 会话。请先保存所有工作。");
        Add("The profile could not be read. Check the installed settings.",
            "Не удалось прочитать профиль. Проверьте настройки Second Seat.",
            "无法读取配置。请检查 Second Seat 设置。");
        Add("Use Ctrl + Alt + F10 to switch control between desktops.",
            "Нажмите Ctrl + Alt + F10, чтобы переключить управление между рабочими столами.",
            "按 Ctrl + Alt + F10 在两个桌面之间切换控制权。");
        Add("Dedicated USB input is active.",
            "Место 2 использует отдельные USB-устройства.",
            "席位 2 正在使用独立的 USB 输入设备。");
        Add("Edits are pending. Opening a seat uses the saved settings.",
            "Есть несохранённые изменения. Место откроется с последними сохранёнными настройками.",
            "更改尚未保存。开启席位时将使用上次保存的设置。");
        Add("Start the service to make the second seat available.",
            "Запустите службу, чтобы открыть второе место.",
            "请先启动服务，然后开启第二个席位。");
        Add("Dedicated devices stay paused until you release them or open seat 2.",
            "Устройства отключены. Нажмите «Вернуть устройства» или откройте место 2.",
            "独立设备已暂停。点击“释放设备”或开启席位 2 即可恢复。");
        Add("Windows on the second display move to your main desktop.",
            "Окна со второго монитора переместятся на основной рабочий стол.",
            "第二台显示器上的窗口将移至主桌面。");
        Add("Waiting for Windows…","Ожидаем ответа Windows…","正在等待 Windows 响应…");
        Add("Windows could not finish this action.","Windows не удалось выполнить действие.","Windows 无法完成此操作。");
        Add("Input is not ready. Try Ctrl + Alt + F10 on the main keyboard.",
            "Ввод пока недоступен. Нажмите Ctrl + Alt + F10 на основной клавиатуре.",
            "输入尚未就绪。请在主键盘上按 Ctrl + Alt + F10。");
        Add("The service is no longer ready for that action.",
            "Состояние службы изменилось. Повторите действие.",
            "服务状态已变更。请重试。");
        Add("Requested the Windows desktop on seat 2.",
            "Отправлен запрос на запуск рабочего стола Windows на месте 2.",
            "已请求在席位 2 上启动 Windows 桌面。");
        Add("If a banner appears, click it. Ctrl + Alt + F10 returns control.",
            "Если появится полоска, нажмите на неё. Чтобы вернуть управление, нажмите Ctrl + Alt + F10.",
            "如果出现提示条，请点击它。按 Ctrl + Alt + F10 可切回主桌面。");
        Add("Windows approval was cancelled.","Подтверждение в Windows отменено.","已取消 Windows 授权。");

        // The control client emits plain English keys, never translated protocol values.
        Add("The installed Second Seat files could not be verified.",
            "Не удалось проверить установленные файлы Second Seat.",
            "无法验证已安装的 Second Seat 文件。");
        Add("Use the panel on the main desktop.","Откройте панель на основном рабочем столе.","请在主桌面上打开控制面板。");
        Add("Cannot locate Program Files.","Не найдена папка Program Files.","找不到 Program Files 文件夹。");
        Add("Second Seat is not installed.","Second Seat не установлен.","尚未安装 Second Seat。");
        Add("This installation could not be verified for the current account.",
            "Не удалось проверить установку для текущей учётной записи.",
            "无法验证当前账户的安装信息。");
        Add("The installation folder is redirected.","Папка установки перенаправлена.","安装文件夹已重定向。");
        Add("Cannot verify the Second Seat service.","Не удалось проверить службу Second Seat.","无法验证 Second Seat 服务。");
        Add("Unknown service action.","Неизвестная команда службы.","未知的服务操作。");
        Add("The service state has changed. Check its status and try again.",
            "Состояние службы изменилось. Проверьте её статус и повторите попытку.",
            "服务状态已变更。请检查服务状态并重试。");
        Add("Cannot verify the Second Seat connection.",
            "Не удалось проверить подключение к Second Seat.","无法验证与 Second Seat 的连接。");
        Add("Unrecognized Second Seat status.","Неизвестное состояние Second Seat.","无法识别 Second Seat 状态。");
        Add("The service is stopped.","Служба остановлена.","服务已停止。");
        Add("Connecting to Second Seat…","Подключаемся к Second Seat…","正在连接 Second Seat…");
        Add("The connection to Second Seat closed.","Соединение с Second Seat закрыто.","与 Second Seat 的连接已关闭。");
        Add("Waiting for the service.","Ожидаем ответа службы.","正在等待服务响应。");
        Add("The service is not running.","Служба не запущена.","服务未运行。");
        Add("Unable to connect to the Second Seat service.",
            "Не удалось подключиться к службе Second Seat.","无法连接到 Second Seat 服务。");
    }
}

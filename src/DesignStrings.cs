static partial class L10n
{
    static void AddDesign()
    {
        Add("Home","Главная","主页");
        Add("Account","Учётная запись","账户");
        Add("Display & sound","Экран и звук","显示和声音");
        Add("Input","Устройства","输入设备");
        Add("Session & apps","Приложения","会话和应用");
        Add("User services","Службы","用户服务");
        Add("System","Система","系统");
        Add("Selected","Выбрано","已选中");
        Add("Minimize","Свернуть","最小化");
        Add("Close","Закрыть","关闭");

        Add("Windows account","Учётная запись Windows","Windows 账户");
        Add("Use a separate local Windows account for seat 2.","Для второго места нужна отдельная локальная учётная запись.","请为席位 2 使用单独的 Windows 本地账户。");
        Add("Local account","Локальная учётная запись","本地账户");
        Add("Choose local account","Выберите учётную запись","选择本地账户");
        Add("Windows password","Пароль Windows","Windows 密码");
        Add("Windows Hello PINs won’t work here. Second Seat encrypts and saves the password on this PC for automatic sign-in.",
            "ПИН-код Windows Hello не подходит. Для автоматического входа Second Seat шифрует пароль и сохраняет его на этом ПК.",
            "此处无法使用 Windows Hello PIN。为了自动登录，Second Seat 会将密码加密保存在这台电脑上。");

        Add("Monitor","Монитор","显示器");
        Add("Choose monitor","Выберите монитор","选择显示器");
        Add("Gaming Display","Игровой монитор","游戏显示器");
        Add("Refresh rate","Частота","刷新率");
        Add("Choose refresh rate","Частота","选择刷新率");
        Add("Auto","Авто","自动");
        Add("Identify","Определить","识别");
        Add("Identify monitor","Определить монитор","识别显示器");
        Add("Show the monitor name on the selected display.","Показать название на выбранном мониторе.","在所选显示器上显示其名称。");
        Add("Auto follows Windows. Each monitor keeps its own refresh rate.","У каждого монитора своя частота. «Авто» берёт её из Windows.","选择“自动”即可使用 Windows 设置。每台显示器单独保存刷新率。");
        Add("Audio output","Вывод звука","音频输出");
        Add("Choose audio output","Выберите устройство вывода","选择音频输出设备");
        Add("Windows default","Как в Windows","Windows 默认设备");
        Add("Choose speakers or headphones for seat 2. Windows default follows your system settings.",
            "Выберите динамики или наушники для второго места. Режим «Как в Windows» использует системное устройство вывода.",
            "为席位 2 选择扬声器或耳机。选择“Windows 默认设备”即可跟随系统设置。");
        Add("No display selected","Монитор не выбран","未选择显示器");
        Add("Display disconnected","Монитор отключён","显示器已断开连接");
        Add("{0} (disconnected)","{0} (нет подключения)","{0}（已断开连接）");
        Add("Choose a display for the second seat.","Выберите монитор для второго места.","选择席位 2 的显示器。");

        Add("Use main mouse and keyboard only","Использовать только основную мышь и клавиатуру","仅使用席位 1 的鼠标和键盘");
        Add("Press {0} to switch between seats.","Переключайтесь между местами с помощью {0}.","按 {0} 在两个席位之间切换。");
        Add("Choose Find, then move the mouse or press a key.","Нажмите «Найти», затем сдвиньте мышь или нажмите клавишу.","点击“查找”，然后移动鼠标或按下键盘上的任意键。");
        Add("Dedicated USB","Отдельные USB-устройства","专用 USB 设备");
        Add("Pause on close","Отключать при выходе","关闭时停用");
        Add("Mouse","Мышь","鼠标");
        Add("Keyboard","Клавиатура","键盘");
        Add("Find","Найти","查找");
        Add("Find mouse","Найти мышь","查找鼠标");
        Add("Find keyboard","Найти клавиатуру","查找键盘");
        Add("Pause mouse on close","Отключать мышь при выходе","关闭时停用鼠标");
        Add("Pause keyboard on close","Отключать клавиатуру при выходе","关闭时停用键盘");
        Add("Keep this device inactive after closing the seat.","Оставить устройство отключённым после закрытия второго места.","关闭工作位后保持设备停用。");
        Add("Paused devices stay off until you reopen seat 2 or choose Release devices.",
            "Чтобы включить устройства, снова откройте второе место или нажмите «Вернуть устройства».",
            "设备将保持停用，直到您重新开启席位 2 或点击“释放设备”。");
        Add("Allow takeover from main controls","Разрешить управление с основного места","允许席位 1 接管控制");
        Add("Available with a dedicated USB pair.","Для этого нужны отдельные USB-мышь и клавиатура.","需为席位 2 配备专用 USB 鼠标和键盘。");
        Add("Press {0} to take over. Press again to return.","Нажмите {0} для перехвата и ещё раз для возврата.","按 {0} 接管控制，再按一次即可返回。");

        Add("Apps only","Только приложения","仅运行应用");
        Add("Skip Explorer when possible. Start desktop brings it back.","Проводник можно вернуть кнопкой «Открыть рабочий стол».","尽量跳过资源管理器。点击“启动桌面”即可恢复。");
        Add("Startup apps","Автозагрузка","启动应用");
        Add("Remove","Убрать","移除");
        Add("Add app","Добавить","添加应用");
        Add("Launch these apps as the second user when seat 2 opens.","Запускать приложения от имени второго пользователя при открытии его рабочего места.","开启席位 2 时，以第二个用户的身份启动这些应用。");
        Add("No startup apps selected.","Приложения для автозапуска не выбраны.","尚未选择启动应用。");
        Add("Windows apps","Приложения Windows","Windows 应用");
        Add("Choose apps for the second seat","Выберите приложения для второго места","为席位 2 选择应用");
        Add("Choose up to 24 apps.","Можно выбрать до 24 приложений.","最多可选择 24 个应用。");
        Add("Choose a local .exe file.","Выберите файл .exe на этом компьютере.","请选择本地 .exe 文件。");
        Add("Close after sign-in","Закрывать после входа","登录后关闭");
        Add("Windows Widgets","Мини-приложения Windows","Windows 小组件");
        Add("Phone Link","Связь с телефоном","手机连接");
        Add("Xbox Game Bar","Xbox Game Bar","Xbox Game Bar");
        Add("Close {0}","Закрывать «{0}»","关闭“{0}”");
        Add("Close {0} only on seat 2. Windows may restart it.","Закрывать «{0}» только на втором месте. Windows может запустить приложение снова.","仅在席位 2 关闭“{0}”。Windows 可能会重新启动该应用。");

        Add("Pause selected services","Приостанавливать выбранные службы","暂停所选服务");
        Add("Check seat 2 once, 10 seconds after it opens.","Одна проверка через 10 секунд после запуска второго места.","开启席位 2 后等待 10 秒并检查一次。");
        Add("Only running services owned by the second session are eligible.","Только запущенные службы второго сеанса.","仅影响第二个会话中正在运行的用户服务。");
        Add("Second account only","Только для второго места","仅限第二个账户");
        Add("OFF","ВЫКЛ.","已关闭");
        Add("CHOOSE SERVICES","ВЫБЕРИТЕ СЛУЖБЫ","请选择服务");
        Add("{0} OF {1} SELECTED","ВЫБРАНО {0} ИЗ {1}","已选择 {0} 项，共 {1} 项");
        Add("Screen capture","Захват экрана","屏幕捕获");
        Add("Screen recording may stop.","Запись экрана может прерваться.","屏幕录制可能会停止。");
        Add("Game DVR","Запись игр (Game DVR)","游戏录制 (Game DVR)");
        Add("Xbox Game Bar may stop saving clips.","Xbox Game Bar может перестать сохранять клипы.","Xbox Game Bar 可能无法保存游戏片段。");
        Add("Connected devices","Подключённые устройства","已连接的设备");
        Add("Phone Link may disconnect.","Приложение «Связь с телефоном» может потерять соединение.","“手机连接”可能会断开。");
        Add("Mail & calendar sync","Синхронизация почты и календаря","邮件和日历同步");
        Add("Mail, contact and calendar updates may be delayed.","Обновления почты, контактов и календаря могут задержаться.","邮件、联系人和日历的更新可能会延迟。");
        Add("Windows may restart services. Use Resume services to restore them.","Windows может перезапустить службы. Для ручного запуска нажмите «Возобновить службы» на главной.","Windows 可能会重启服务。也可以点击“恢复服务”手动启动。");

        Add("Reduce RDP CPU usage","Снизить нагрузку RDP на процессор","降低 RDP 的 CPU 占用");
        Add("Keep the display at its selected refresh rate.","Частота обновления монитора не изменится.","保留所选的显示器刷新率。");
        Add("Limit the extra RDP video stream to reduce CPU usage.","Ограничить дополнительный видеопоток RDP для снижения нагрузки на процессор.","限制额外的 RDP 视频流以降低 CPU 占用。");
        Add("Start service with Windows","Запускать службу вместе с Windows","随 Windows 启动服务");
        Add("Seat 2 stays closed until you open it.","Второе место запускается вручную.","席位 2 仍需手动开启。");
        Add("Start the service at boot and show the tray icon at sign-in.","Запускать службу при загрузке компьютера и показывать значок в трее после входа.","开机时启动服务，登录后在系统托盘显示图标。");
        Add("Service controls","Управление службой","服务控制");
        Add("Close seat 2 before choosing Stop service on Home. Stopping the service releases paused USB devices.",
            "Закройте второе место и нажмите «Остановить службу» на главной. Отключённые USB-устройства вернутся основному месту.",
            "先关闭席位 2，再在主页点击“停止服务”以释放已停用的 USB 设备。");
        Add("Use Start service on Home to bring it back.","Чтобы снова запустить службу, нажмите «Запустить службу» на главной.","在主页点击“启动服务”即可重新启动。");
    }
}

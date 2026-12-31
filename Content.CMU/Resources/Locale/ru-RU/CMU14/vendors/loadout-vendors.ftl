## Автомат экипировки

# Вкладки
cmu-loadout-category-general = Общие

# Роли в порядке меню выбора персонажа
cmu-loadout-role-commanding-officer = Командующий офицер
cmu-loadout-role-executive-officer = Исполнительный офицер
cmu-loadout-role-staff-officer = Штабной офицер
cmu-loadout-role-advisor = Советник
cmu-loadout-role-intelligence-officer = Офицер разведки
cmu-loadout-role-chief-medical-officer = Главный медицинский офицер
cmu-loadout-role-chief-mp-officer = Начальник военной полиции
cmu-loadout-role-engineering-officer = Инженерный офицер
cmu-loadout-role-logistics-officer = Офицер логистики
cmu-loadout-role-transport-pilot = Пилот транспортника
cmu-loadout-role-gunship-pilot = Пилот штурмовика
cmu-loadout-role-fighter-pilot = Пилот истребителя
cmu-loadout-role-fighter-systems-officer = Оператор вооружения истребителя
cmu-loadout-role-dropship-crew-chief = Бортмеханик
cmu-loadout-role-vehicle-commander = Командир бронетехники
cmu-loadout-role-vehicle-crewman = Член экипажа бронетехники
cmu-loadout-role-medical-officer = Медицинский офицер
cmu-loadout-role-nurse = Медбрат
cmu-loadout-role-military-policeman = Военный полицейский
cmu-loadout-role-engineering-technician = Инженерный техник
cmu-loadout-role-logistics-technician = Техник логистики
cmu-loadout-role-mortar-operator = Оператор миномёта
cmu-loadout-role-drone-operator = Оператор дронов
cmu-loadout-role-support-synthetic = Синтетик поддержки
cmu-loadout-role-working-joe = Рабочий Джо
cmu-loadout-role-auxiliary-staff = Вспомогательный персонал
cmu-loadout-role-section-sergeant = Старший сержант
cmu-loadout-role-squad-leader = Командир отряда
cmu-loadout-role-radio-telephone-operator = Командир огневой группы
cmu-loadout-role-rifleman = Стрелок
cmu-loadout-role-automatic-rifleman = Пулемётчик
cmu-loadout-role-weapons-specialist = Специалист по вооружению
cmu-loadout-role-combat-technician = Боевой техник
cmu-loadout-role-hospital-corpsman = Госпитальный санитар

# Боковое меню
cmu-loadout-section-general = ОБЩИЕ
cmu-loadout-section-operation-command = КОМАНДОВАНИЕ
cmu-loadout-section-department-command = ОФИЦЕРЫ
cmu-loadout-section-flight-crew = АВИАЦИЯ
cmu-loadout-section-vehicle-crew = ЭКИПАЖ БРОНЕТЕХНИКИ
cmu-loadout-section-support = ПОДДЕРЖКА
cmu-loadout-section-infantry-nco = СЕРЖАНТСКИЙ СОСТАВ
cmu-loadout-section-line-infantry = ЛИНЕЙНАЯ ПЕХОТА
cmu-loadout-role-yours = {$role} « ВЫ

# Ячейки экипировки
cmu-loadout-slot-eyes = Глаза
cmu-loadout-slot-head = Голова
cmu-loadout-slot-mask = Маска
cmu-loadout-slot-jumpsuit = Форма
cmu-loadout-slot-outerClothing = Верхняя одежда
cmu-loadout-slot-gloves = Перчатки
cmu-loadout-slot-belt = Пояс
cmu-loadout-slot-shoes = Обувь
cmu-loadout-slot-suitstorage = Крепление на костюме
cmu-loadout-slot-back = Спина
cmu-loadout-slot-pocket1 = Левый карман
cmu-loadout-slot-pocket2 = Правый карман
cmu-loadout-slot-neck = Шея
cmu-loadout-slot-ears = Левое ухо
cmu-loadout-slot-ears2 = Правое ухо

## Выдача и сохранение комплектов

cmu-loadout-vendor-title = Автомат экипировки
cmu-loadout-vendor-cannot-use = Вы не можете пользоваться этим автоматом.
cmu-loadout-vendor-no-id = Наденьте свою ID-карту, чтобы воспользоваться автоматом.
cmu-loadout-vendor-wrong-job = В этом автомате нет снаряжения для вашей роли.
cmu-loadout-vendor-load-failed = Не удалось загрузить ваши комплекты. Повторите попытку позже.
cmu-loadout-vendor-still-loading = Ваши комплекты ещё загружаются.
cmu-loadout-vendor-empty-tab = КОМПЛЕКТОВ НЕТ. НАДЕНЬТЕ СНАРЯЖЕНИЕ И НАЖМИТЕ «СОХРАНИТЬ НАДЕТОЕ».
cmu-loadout-vendor-bad-name = Это название недопустимо.
cmu-loadout-vendor-full = Достигнут лимит сохранённых комплектов ({$max}).
cmu-loadout-vendor-name-taken = У этой роли уже есть комплект «{$name}».
cmu-loadout-vendor-nothing-worn = На вас нет снаряжения, которое можно сохранить.
cmu-loadout-vendor-saved = Комплект «{$name}» сохранён.
cmu-loadout-vendor-reloading = После последней выдачи автомат ещё пополняет запасы.
cmu-loadout-vendor-printed = Выдан комплект «{$name}».
cmu-loadout-vendor-printed-missing = Комплект «{$name}» выдан не полностью. Не удалось выдать {$missing} {$missing ->
    [one] предмет
    [few] предмета
   *[other] предметов
}.
cmu-loadout-vendor-print-empty = В наличии нет ни одного предмета из комплекта «{$name}». Комплект не выдан.
cmu-loadout-vendor-overwritten = Комплект «{$name}» заменён снаряжением, которое сейчас на вас.
cmu-loadout-vendor-deleted = Комплект «{$name}» удалён.
cmu-loadout-vendor-import-wait = Подождите немного перед следующим импортом.
cmu-loadout-vendor-import-no-player = Игрок с именем {$player} не найден.
cmu-loadout-vendor-import-none = У игрока {$player} нет сохранённых комплектов для доступных здесь ролей.
cmu-loadout-vendor-import-failed = Не удалось загрузить комплекты игрока {$player}. Повторите попытку позже.
cmu-loadout-vendor-imported = Импортирован комплект «{$name}» игрока {$player}.
cmu-loadout-vendor-item-count = {$count} {$count ->
    [one] ПРЕДМЕТ
    [few] ПРЕДМЕТА
   *[other] ПРЕДМЕТОВ
}
cmu-loadout-vendor-move-up = Переместить выше
cmu-loadout-vendor-move-down = Переместить ниже
cmu-loadout-vendor-pin = ЗАКРЕПИТЬ
cmu-loadout-vendor-pin-tooltip = Закрепить комплект вверху списка.
cmu-loadout-vendor-unpin = ОТКРЕПИТЬ
cmu-loadout-vendor-unpin-tooltip = Вернуть комплект на прежнее место в списке.
cmu-loadout-vendor-select = ВЫБРАТЬ
cmu-loadout-vendor-status-reloading = ДО СЛЕДУЮЩЕЙ ВЫДАЧИ {$time}
cmu-loadout-vendor-status-ready = ГОТОВО К ВЫДАЧЕ
cmu-loadout-vendor-save-button = СОХРАНИТЬ НАДЕТОЕ
cmu-loadout-vendor-import-button = ИМПОРТ
cmu-loadout-vendor-cancel = ОТМЕНА
cmu-loadout-vendor-import-player = Игрок
cmu-loadout-vendor-import-title = Импорт комплекта
cmu-loadout-vendor-save-title = Сохранение комплекта
cmu-loadout-vendor-save-name = Название
cmu-loadout-vendor-import-hint = ВВЕДИТЕ ИМЯ ИГРОКА, ЧТОБЫ УВИДЕТЬ ЕГО КОМПЛЕКТЫ.
cmu-loadout-vendor-save-hint = СОХРАНИТ НАДЕТОЕ СНАРЯЖЕНИЕ В ВЫБРАННОМ ПРОФИЛЕ.
cmu-loadout-vendor-import-confirm = ПОКАЗАТЬ КОМПЛЕКТЫ
cmu-loadout-vendor-save-confirm = СОХРАНИТЬ

## Просмотр комплекта

cmu-loadout-viewer-title = Комплект экипировки
cmu-loadout-viewer-window-title = {$name} ({$category})
cmu-loadout-viewer-print = ВЫДАТЬ
cmu-loadout-viewer-overwrite = ПЕРЕЗАПИСАТЬ
cmu-loadout-viewer-delete = УДАЛИТЬ
cmu-loadout-viewer-confirm = ПОДТВЕРДИТЬ?
cmu-loadout-viewer-empty-slot = {$slot} — пусто
cmu-loadout-viewer-missing-item = НЕИЗВЕСТНЫЙ ПРЕДМЕТ ({$id})
cmu-loadout-viewer-slot-contents = {$slot} // содержимое
cmu-loadout-viewer-all-contents = Весь комплект // {$count} {$count ->
    [one] предмет
    [few] предмета
   *[other] предметов
}
cmu-loadout-viewer-nothing = В ЭТОЙ ЯЧЕЙКЕ НИЧЕГО НЕ СОХРАНЕНО.
cmu-loadout-viewer-row-amount = {$item} (×{$amount})

## Экраны терминала

cmu-loadout-terminal-heading = COLMARTECH // АВТОМАТ ВЫДАЧИ ЭКИПИРОВКИ
cmu-loadout-terminal-network-default = СЕТЬ СНАБЖЕНИЯ
cmu-loadout-terminal-link-local = МЕСТНЫЕ ЗАПАСЫ
cmu-loadout-terminal-link-none = НЕТ ПОДКЛЮЧЁННЫХ АВТОМАТОВ
cmu-loadout-terminal-link-count = {$count ->
    [one] ПОДКЛЮЧЁН {$count} АВТОМАТ
    [few] ПОДКЛЮЧЕНО {$count} АВТОМАТА
   *[other] ПОДКЛЮЧЕНО {$count} АВТОМАТОВ
}
cmu-loadout-terminal-prompt-loading = ЗАГРУЗКА ДАННЫХ ПОЛЬЗОВАТЕЛЯ…
cmu-loadout-terminal-prompt-empty = ПРОФИЛЬ «{$profile}» // НЕТ КОМПЛЕКТОВ.
cmu-loadout-terminal-prompt = ПРОФИЛЬ «{$profile}» // {$count} {$count ->
    [one] КОМПЛЕКТ
    [few] КОМПЛЕКТА
   *[other] КОМПЛЕКТОВ
}. ВЫБЕРИТЕ КОМПЛЕКТ.
cmu-loadout-terminal-slots = СОХРАНЕНО {$used}/{$max}
cmu-loadout-terminal-tag-loading = СВЯЗЬ…
cmu-loadout-terminal-tag-ready = ГОТОВО
cmu-loadout-terminal-tag-restock = ПАУЗА {$time}
cmu-loadout-terminal-tag-input = ВВОД
cmu-loadout-terminal-save-heading = НОВЫЙ КОМПЛЕКТ
cmu-loadout-terminal-import-heading = ИМПОРТ КОМПЛЕКТА
cmu-loadout-viewer-prompt = ВЫБЕРИТЕ ЯЧЕЙКУ, ЧТОБЫ УВИДЕТЬ ЕЁ СОДЕРЖИМОЕ.
cmu-loadout-viewer-heading = КОМПЛЕКТ «{$name}»
cmu-loadout-viewer-subheading = ПРОФИЛЬ «{$profile}» · {$count} {$count ->
    [one] ПРЕДМЕТ
    [few] ПРЕДМЕТА
   *[other] ПРЕДМЕТОВ
} · ВЕРСИЯ {$version}

# Сети снабжения
cmu-loadout-network-general = ОБЩАЯ СЕТЬ СНАБЖЕНИЯ
cmu-loadout-network-govfor = СЕТЬ СНАБЖЕНИЯ ГОВФОР
cmu-loadout-network-opfor = СЕТЬ СНАБЖЕНИЯ ОПФОР

# Комплекты другого взвода или фракции
cmu-loadout-terminal-tag-foreign = КОМПЛЕКТ {$faction}
cmu-loadout-vendor-foreign-tooltip = Фракция при сохранении — {$faction}. Для недоступного снаряжения автомат подберёт ближайшие аналоги. Замену оружию вы выбираете сами.
cmu-loadout-viewer-swapped = {$status} · ЗАМЕНЕНО {$count}
cmu-loadout-viewer-swap-row = » {$item}
cmu-loadout-viewer-swap-tooltip = Местные автоматы не выдают этот предмет. Вместо него вы получите ближайший аналог.
cmu-loadout-viewer-swap-chosen-tooltip = Местные автоматы не выдают этот предмет. Вместо него вы получите выбранную замену.
cmu-loadout-viewer-swap-none = » НЕТ АНАЛОГА
cmu-loadout-viewer-swap-weapon-none = » ВЫБЕРИТЕ ОРУЖИЕ
cmu-loadout-viewer-swap-weapon-tooltip = Здесь нет такого оружия. Выберите другое, и автомат подберёт к нему магазины.
cmu-loadout-viewer-swap-weapon-automatic = Без замены
cmu-loadout-viewer-swap-attachment-none = » ВЫБЕРИТЕ ОБВЕС
cmu-loadout-viewer-swap-attachment-tooltip = Здесь нельзя получить этот обвес для вашего оружия. Выберите совместимый обвес.
cmu-loadout-viewer-swap-attachment-automatic = Без замены
cmu-loadout-viewer-swap-ammo-none = » ВЫБЕРИТЕ БОЕПРИПАСЫ
cmu-loadout-viewer-swap-ammo-tooltip = Здесь нет таких боеприпасов для вашего оружия. Выберите другой подходящий тип.
cmu-loadout-viewer-swap-ammo-automatic = Отменить выбор
cmu-loadout-viewer-swap-change = СМЕНИТЬ
cmu-loadout-viewer-swap-close = ЗАКРЫТЬ
cmu-loadout-viewer-swap-automatic = Подобрать ближайший аналог

# Штатные комплекты из default_kits.yml
cmu-loadout-default-uscm-rifleman = КМП США · Стрелок
cmu-loadout-default-uscm-smartgunner = КМП США · Оператор смартгана
cmu-loadout-default-uscm-corpsman = КМП США · Санитар
cmu-loadout-default-lacn-rifleman = ЛАКФ · Стрелок
cmu-loadout-default-lacn-smartgunner = ЛАКФ · Пулемётчик
cmu-loadout-default-lacn-corpsman = ЛАКФ · Санитар
cmu-loadout-default-upp-rifleman = СПН · Стрелок
cmu-loadout-default-upp-smartgunner = СПН · Оператор смартгана
cmu-loadout-default-upp-corpsman = СПН · Санитар
cmu-loadout-default-bear-rifleman = ЧВК «Медведь» · Стрелок
cmu-loadout-default-bear-smartgunner = ЧВК «Медведь» · Пулемётчик
cmu-loadout-default-bear-corpsman = ЧВК «Медведь» · Санитар
cmu-loadout-default-weyu-rifleman = ЧВК Ве-Ю · Стрелок
cmu-loadout-default-weyu-smartgunner = ЧВК Ве-Ю · Оператор смартгана
cmu-loadout-default-weyu-corpsman = ЧВК Ве-Ю · Санитар
cmu-loadout-default-cmbciu-rifleman = ОГ БКМ · Стрелок
cmu-loadout-default-cmbciu-smartgunner = ОГ БКМ · Оператор смартгана
cmu-loadout-default-cmbciu-corpsman = ОГ БКМ · Санитар
cmu-loadout-default-hazops-rifleman = РХБЗ США · Стрелок
cmu-loadout-default-hazops-smartgunner = РХБЗ США · Оператор смартгана
cmu-loadout-default-hazops-corpsman = РХБЗ США · Санитар
cmu-loadout-default-vaipo-rifleman = VAIPO · Стрелок
cmu-loadout-default-vaipo-smartgunner = VAIPO · Пулемётчик
cmu-loadout-default-vaipo-corpsman = VAIPO · Санитар
cmu-loadout-default-rmc-rifleman = ИТМ · Стрелок
cmu-loadout-default-rmc-smartgunner = ИТМ · Оператор смартгана
cmu-loadout-default-rmc-corpsman = ИТМ · Санитар
cmu-loadout-default-prodigysf-rifleman = «Продиджи» · Стрелок
cmu-loadout-default-prodigysf-smartgunner = «Продиджи» · Оператор смартгана
cmu-loadout-default-prodigysf-corpsman = «Продиджи» · Санитар
cmu-loadout-default-corpsman-note = Универсальный комплект для затяжных боёв. Нажмите Alt+C, чтобы изготовить до 175 наборов от травм и до 175 наборов от ожогов.
cmu-loadout-terminal-default-heading = ШТАТНЫЕ КОМПЛЕКТЫ ({$count})
cmu-loadout-viewer-default-heading = ШТАТНЫЙ КОМПЛЕКТ «{$name}»
cmu-loadout-viewer-default-subheading = {$platoon} · ШТАТНОЕ СНАРЯЖЕНИЕ · {$count} {$count ->
    [one] ПРЕДМЕТ
    [few] ПРЕДМЕТА
   *[other] ПРЕДМЕТОВ
}
cmu-loadout-vendor-default-copied = Копия сохранена под названием «{$name}».

# Общие комплекты до конца раунда
cmu-loadout-viewer-make-public = ПОДЕЛИТЬСЯ
cmu-loadout-viewer-make-public-tooltip = Открыть комплект союзникам до конца раунда. Если вы перезапишете комплект, они увидят изменения.
cmu-loadout-viewer-make-private = СКРЫТЬ
cmu-loadout-viewer-make-private-tooltip = Убрать комплект из общего списка. Другие игроки сохранят свои копии и смогут импортировать комплект по вашему имени.
cmu-loadout-viewer-picture = ОБЗОР
cmu-loadout-viewer-picture-tooltip = Показать весь комплект на одной странице.
cmu-loadout-picture-title = Обзор комплекта «{$name}»
cmu-loadout-picture-subheading = {$role} · {$count} {$count ->
    [one] предмет
    [few] предмета
   *[other] предметов
}
cmu-loadout-picture-subheading-faction = {$role} · {$faction} · {$count} {$count ->
    [one] предмет
    [few] предмета
   *[other] предметов
}
cmu-loadout-picture-amount = ×{$amount}
cmu-loadout-viewer-copy = СОХРАНИТЬ КОПИЮ
cmu-loadout-viewer-copy-tooltip = Сохранить копию комплекта для этой роли в вашем списке.
cmu-loadout-viewer-close = ЗАКРЫТЬ
cmu-loadout-viewer-public-title = {$name} (автор — {$owner})
cmu-loadout-viewer-public-heading = ОБЩИЙ КОМПЛЕКТ «{$name}»
cmu-loadout-viewer-public-subheading = АВТОР — {$owner} · {$count} {$count ->
    [one] ПРЕДМЕТ
    [few] ПРЕДМЕТА
   *[other] ПРЕДМЕТОВ
}
cmu-loadout-terminal-tag-public = ОБЩИЙ
cmu-loadout-viewer-filled = ПОЛНЫЙ
cmu-loadout-viewer-filled-tooltip = Внутри есть всё, что обычно входит в комплект поставки.
cmu-loadout-terminal-public-heading = ОБЩИЕ В ЭТОМ РАУНДЕ ({$count})
cmu-loadout-terminal-public-owner = АВТОР — {$owner}
cmu-loadout-vendor-public-tooltip = Союзники могут пользоваться этим комплектом до конца раунда.
cmu-loadout-vendor-made-public = Комплект «{$name}» доступен союзникам до конца раунда.
cmu-loadout-vendor-made-private = Комплект «{$name}» убран из общего списка. Импорт по имени игрока по-прежнему доступен.
cmu-loadout-vendor-public-full = Достигнут лимит общих комплектов ({$max}).
cmu-loadout-vendor-public-gone = Общий доступ к этому комплекту закрыт.
cmu-loadout-vendor-public-copied = Сохранена копия комплекта «{$name}» игрока {$owner}.

# Выбор комплекта для импорта
cmu-loadout-import-list-heading = КОМПЛЕКТЫ ИГРОКА {$player}
cmu-loadout-import-list-hint = ПЕРЕД ИМПОРТОМ МОЖНО ПРОСМОТРЕТЬ СОСТАВ КОМПЛЕКТА.
cmu-loadout-import-list-count = {$count} {$count ->
    [one] КОМПЛЕКТ
    [few] КОМПЛЕКТА
   *[other] КОМПЛЕКТОВ
}
cmu-loadout-import-list-search = Поиск по комплектам
cmu-loadout-import-list-view = ОТКРЫТЬ

# Предпросмотр перед импортом
cmu-loadout-viewer-import = ИМПОРТ
cmu-loadout-viewer-cancel = ОТМЕНА
cmu-loadout-viewer-preview-title = Просмотр перед импортом — «{$name}»
cmu-loadout-viewer-preview-heading = ПЕРЕД ИМПОРТОМ // {$name}
cmu-loadout-viewer-preview-from-player = КОМПЛЕКТ ИГРОКА {$player}. ЕЩЁ НЕ СОХРАНЁН.
cmu-loadout-terminal-tag-preview = ПРОСМОТР
cmu-loadout-vendor-public-blocked = Администратор запретил вам делиться комплектами до конца раунда.

# Окно администратора
cmu-loadout-admin-open = Комплекты
cmu-loadout-admin-title = Управление комплектами экипировки
cmu-loadout-admin-heading = УПРАВЛЕНИЕ КОМПЛЕКТАМИ
cmu-loadout-admin-hint = ОБЩИЕ КОМПЛЕКТЫ РАУНДА И ЛИЧНЫЕ КОМПЛЕКТЫ ИГРОКОВ. ЛИЧНЫЕ ДОСТУПНЫ ТОЛЬКО ДЛЯ ПРОСМОТРА.
cmu-loadout-admin-tag = АДМИН
cmu-loadout-admin-shared = ОБЩИЕ В ЭТОМ РАУНДЕ // {$count}
cmu-loadout-admin-filter = Поиск по игроку, комплекту или заметке
cmu-loadout-admin-by = {$character} ({$username})
cmu-loadout-admin-details = {$faction} · {$role} · {$items} {$items ->
    [one] предмет
    [few] предмета
   *[other] предметов
}
cmu-loadout-admin-none-shared = Общих комплектов нет.
cmu-loadout-admin-none-match = Подходящих общих комплектов нет.
cmu-loadout-admin-blocked = ЗАПРЕЩЕНО ДЕЛИТЬСЯ // {$count}
cmu-loadout-admin-player = Имя игрока
cmu-loadout-admin-saved = КОМПЛЕКТЫ ИГРОКА {$player} // {$count} ИЗ {$max}
cmu-loadout-admin-saved-none = СОХРАНЁННЫЕ КОМПЛЕКТЫ
cmu-loadout-admin-saved-hint = Введите имя игрока, чтобы увидеть его комплекты. Игрок может быть не в сети.
cmu-loadout-admin-saved-empty = Нет сохранённых комплектов.
cmu-loadout-admin-role-gone = РОЛЬ УДАЛЕНА. КОМПЛЕКТ НЕ ОТОБРАЖАЕТСЯ В АВТОМАТАХ.
cmu-loadout-admin-items-gone = {$count} {$count ->
    [one] ПРЕДМЕТ БОЛЬШЕ НЕ СУЩЕСТВУЕТ
    [few] ПРЕДМЕТА БОЛЬШЕ НЕ СУЩЕСТВУЮТ
   *[other] ПРЕДМЕТОВ БОЛЬШЕ НЕ СУЩЕСТВУЮТ
}
cmu-loadout-admin-lookup = НАЙТИ
cmu-loadout-admin-lookup-tooltip = Показать все сохранённые комплекты игрока.
cmu-loadout-admin-view = ОТКРЫТЬ
cmu-loadout-admin-view-tooltip = Просмотреть содержимое комплекта.
cmu-loadout-admin-remove = СКРЫТЬ
cmu-loadout-admin-remove-tooltip = Закрыть общий доступ и уведомить владельца. У него останется сохранённый комплект.
cmu-loadout-admin-owner = КОМПЛЕКТЫ
cmu-loadout-admin-owner-tooltip = Показать все комплекты, которые сохранил этот игрок.
cmu-loadout-admin-block = ЗАПРЕТИТЬ
cmu-loadout-admin-block-tooltip = Скрыть все общие комплекты игрока и запретить ему делиться комплектами до конца раунда.
cmu-loadout-admin-unblock = РАЗРЕШИТЬ
cmu-loadout-admin-unblock-tooltip = Снова разрешить игроку делиться комплектами.
cmu-loadout-admin-view-status = КОМПЛЕКТ ИГРОКА {$player}. ТОЛЬКО ПРОСМОТР.
cmu-loadout-admin-no-player = Игрок с именем {$player} не найден.
cmu-loadout-admin-lookup-failed = Не удалось найти игрока {$player}. Ошибка — {$error}
cmu-loadout-admin-read-failed = Не удалось прочитать комплекты игрока {$player}. Подробности в журнале сервера.
cmu-loadout-admin-command-description = Открывает окно управления общими и личными комплектами экипировки игроков.
cmu-loadout-admin-command-help = Введите loadoutadmin [имя игрока]
cmu-loadout-admin-command-arg-player = [имя игрока]
cmu-loadout-public-removed-notice = Администратор закрыл общий доступ к комплекту «{$name}». Ваша копия сохранена.
cmu-loadout-public-blocked-notice = Администратор запретил вам делиться комплектами до конца раунда.

# Переименование
cmu-loadout-viewer-rename = ПЕРЕИМЕНОВАТЬ
cmu-loadout-vendor-rename-title = Переименование комплекта
cmu-loadout-terminal-rename-heading = ПЕРЕИМЕНОВАНИЕ КОМПЛЕКТА
cmu-loadout-vendor-rename-hint = ПЕРЕИМЕНОВАТЬ «{$name}» В ТОМ ЖЕ ПРОФИЛЕ.
cmu-loadout-vendor-rename-confirm = ПЕРЕИМЕНОВАТЬ
cmu-loadout-vendor-renamed = Комплект «{$old}» переименован в «{$name}».

# Наличие снаряжения
cmu-loadout-viewer-stock = {$status} · В НАЛИЧИИ {$available}/{$total}
cmu-loadout-viewer-stock-tooltip = Сейчас нельзя получить {$missing} {$missing ->
    [one] предмет
    [few] предмета
   *[other] предметов
}. Автомат выдаст остальную часть комплекта.

# Кейс с выданным снаряжением
cmu-loadout-kit-name = Комплект «{$name}» ({$owner})

# Список недостачи при неполной выдаче
cmu-loadout-shortage-list-name = Список недостачи для комплекта «{$name}»
cmu-loadout-shortage-list-header = [head=2]Не выдано[/head]
    Комплект «[bold]{$name}[/bold]»
    Получатель — {$owner}
    {""}
cmu-loadout-shortage-list-line = • {$item} ×{$count}

# Причины недостачи
cmu-loadout-shortage-container = НЕТ КОНТЕЙНЕРА
cmu-loadout-shortage-gone = ПРЕДМЕТ УДАЛЁН
cmu-loadout-shortage-unfit = НЕ ПОМЕЩАЕТСЯ
cmu-loadout-shortage-notstocked = ЗДЕСЬ НЕ ВЫДАЁТСЯ
cmu-loadout-shortage-restricted = НЕДОСТУПНО ДЛЯ ВАШЕЙ РОЛИ
cmu-loadout-shortage-outofstock = НЕТ В НАЛИЧИИ
cmu-loadout-shortage-limit = ЛИМИТ ИСЧЕРПАН
cmu-loadout-shortage-points = НЕ ХВАТАЕТ ОЧКОВ

# Стоимость
cmu-loadout-viewer-cost = {$status} · ЦЕНА {$cost} ИЗ {$have} ОЧК.
cmu-loadout-viewer-cost-typed = {$status} · {$type} {$cost} ИЗ {$have} ОЧК.

# Пополнение комплекта
cmu-loadout-viewer-top-up = ДОБРАТЬ
cmu-loadout-viewer-top-up-tooltip = Выдать недостающее снаряжение с учётом того, что на вас надето и что вы держите в руках.
cmu-loadout-vendor-top-up-complete = У вас уже есть всё из комплекта «{$name}».

# Поиск
cmu-loadout-search = Поиск
cmu-loadout-search-loadouts = Поиск по всем ролям
cmu-loadout-terminal-prompt-search = ПО ВСЕМ РОЛЯМ {$count ->
    [one] НАЙДЕН {$count} КОМПЛЕКТ
    [few] НАЙДЕНО {$count} КОМПЛЕКТА
   *[other] НАЙДЕНО {$count} КОМПЛЕКТОВ
}.

# Редактирование сохранённого комплекта
cmu-loadout-viewer-edit = ИЗМЕНИТЬ
cmu-loadout-viewer-edit-tooltip = Убрать предметы, добавить заметку, создать копию, переименовать или удалить комплект.
cmu-loadout-viewer-done = ГОТОВО
cmu-loadout-viewer-duplicate = КОПИРОВАТЬ
cmu-loadout-viewer-duplicate-tooltip = Сохранить ещё одну копию для этой или другой роли.
cmu-loadout-viewer-note = ЗАМЕТКА
cmu-loadout-viewer-note-tooltip = Добавить короткую заметку. Другие игроки увидят её при просмотре или импорте комплекта.
cmu-loadout-viewer-note-line = ЗАМЕТКА — {$note}
cmu-loadout-viewer-remove-tooltip = Убрать один такой предмет из комплекта.
cmu-loadout-viewer-remove-bag-tooltip = Убрать предмет из комплекта вместе со всем содержимым.
cmu-loadout-vendor-remove-last = Это последний предмет в комплекте. Можно удалить только весь комплект.
cmu-loadout-vendor-duplicate-title = Копирование комплекта
cmu-loadout-terminal-duplicate-heading = КОПИРОВАНИЕ КОМПЛЕКТА
cmu-loadout-vendor-duplicate-hint = СОЗДАТЬ КОПИЮ КОМПЛЕКТА «{$name}».
cmu-loadout-vendor-duplicate-role = Роль
cmu-loadout-vendor-duplicate-confirm = КОПИРОВАТЬ
cmu-loadout-vendor-duplicated = Копия комплекта «{$old}» сохранена под названием «{$name}».
cmu-loadout-vendor-note-title = Заметка к комплекту
cmu-loadout-terminal-note-heading = ЗАМЕТКА К КОМПЛЕКТУ
cmu-loadout-vendor-note-hint = «{$name}» · ОЧИСТИТЕ ПОЛЕ, ЧТОБЫ УДАЛИТЬ ЗАМЕТКУ.
cmu-loadout-vendor-note-text = Заметка
cmu-loadout-vendor-note-confirm = СОХРАНИТЬ

# Вид на персонаже
cmu-loadout-viewer-turn = Повернуть

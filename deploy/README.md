# Развёртывание AEON

## Локальный Windows

Нужны PowerShell 7, .NET SDK 10, PostgreSQL 18 в стандартном каталоге Program Files и Node.js с pnpm. Из корня AEON выполните

```powershell
./scripts/start-local.ps1
```

Скрипт собирает API, Worker и Vue, готовит отдельную базу aeon_local на 127.0.0.1:55439 и запускает API на 127.0.0.1:5180. Три скрытых процесса читают тестовые сети. Тестовые профили Alice, Bob и Admin доступны только в локальном режиме. Для запуска готовой сборки есть флаг -SkipBuild, для запуска без сканеров — -NoWorkers.

Второй запуск из того же каталога останавливается до сборки. Если порт 5180 занят другим процессом, скрипт также заканчивается до изменения файлов или запуска базы. Завершите предыдущий launcher через Ctrl+C перед пересборкой. Сканеры получают уникальный сигнал остановки и завершают свой host. После 15 секунд оставшиеся процессы завершаются принудительно, открытые транзакции PostgreSQL откатываются.

Пароль PostgreSQL хранится через Windows DPAPI в профиле текущего пользователя, внутри AEON/local/postgres.xml. Он не передаётся в аргументах процессов. Временный файл initdb удаляется после инициализации. Одновременная подготовка локальной базы сериализуется именованным mutex. Существующие службы PostgreSQL не меняются.

Логи сканеров находятся в .local/worker-logs. Для остановки выделенного PostgreSQL используйте

```powershell
./scripts/local-db.ps1 -Stop
```

Эта команда не удаляет базу. При обычном завершении API PostgreSQL остаётся запущенным. Все данные, включая учебные сделки, сохраняются между запусками.

## Docker и Linux

Docker CLI на машине разработки отсутствует. Dockerfile и Compose подготовлены и проверены по структуре, но образы ещё не собирались и не запускались. Необходимы Docker Engine и Docker Compose v2.

Скопируйте deploy/compose.env.example в .env корня репозитория и заполните значения. Для контейнеров используются имена AEON_*, которые compose.yaml переводит в настройки ASP.NET. Нужны пароль базы, случайный JWT-ключ в Base64, SMTP с STARTTLS и адрес HTTPS-клиента. Для сканеров задайте RPC URL соответствующей сети. Файл .env исключён из Git и контекста Docker. Ограничьте доступ к нему владельцем, например chmod 600 .env на Linux.

Профили Compose

| Профиль | Сервисы |
|---|---|
| Без профиля | Только PostgreSQL |
| migrate | PostgreSQL и одноразовый запуск миграций |
| app | PostgreSQL, миграции и API с собранным Vue |
| workers | PostgreSQL, миграции и три отдельных сканера |

Команды запуска

```sh
docker compose --profile app --profile workers build
docker compose --profile app --profile workers up -d
```

API и Worker ожидают успешного завершения migrate. Сам migrate ожидает готовности PostgreSQL по pg_isready. При ошибке миграции приложение не запускается. Логи можно читать через docker compose logs --tail=100 api migrate worker-sepolia.

Контейнеры работают с Production и Demo__Enabled=false. Демо-вход и начальное начисление учебных единиц отключены. Образы API и Worker запускаются от пользователя app с непривилегированным UID. Процесс API слушает внутренний порт 8080, опубликованный только на loopback хоста 127.0.0.1:5180. PostgreSQL опубликован на loopback 55432.

## HTTPS и reverse proxy

Внешний доступ организуйте через HTTPS reverse proxy. Передавайте Host, X-Forwarded-Proto и X-Forwarded-For, поддерживайте WebSocket для /hubs/p2p. В AEON_PROXY_IP укажите точный адрес прокси, который видит контейнер API. ASP.NET принимает forwarded headers только от настроенного доверенного прокси. AEON_ORIGIN должен совпадать с адресом браузерного клиента, включая схему и порт, поскольку он входит в подписываемое сообщение владения адресом.

В Production HTTP перенаправляется на HTTPS-порт 443. Прямой HTTP-запрос к контейнеру не заменяет проверку через настроенный TLS proxy. После настройки проверьте /health/live и /health/ready по внешнему HTTPS-адресу. Не публикуйте порт 8080 или 5180 на всех интерфейсах в обход TLS proxy.

## Первый администратор

После миграций создайте первый аккаунт через одноразовую CLI-команду. Адрес и пароль передаются только через окружение. Пример для Bash, без пароля в истории команд

```sh
read -r -p 'Admin email: ' BootstrapAdmin__Email
read -r -s -p 'Admin password (16+ characters): ' BootstrapAdmin__Password
printf '\n'
export BootstrapAdmin__Email BootstrapAdmin__Password
docker compose run --rm --no-deps -e BootstrapAdmin__Email -e BootstrapAdmin__Password api --create-admin
unset BootstrapAdmin__Email BootstrapAdmin__Password
```

Команда откажется работать, если в базе уже есть администратор. После входа подключите TOTP и сохраните резервные коды. Последующие назначения ролей выполняются существующим администратором.

## Постоянные данные

| Том | Содержание |
|---|---|
| aeon_pgdata | PostgreSQL |
| aeon_keys | Ключи ASP.NET Data Protection |
| aeon_evidence | Зашифрованные вложения и каталог LocalApplicationData |

Ключи Data Protection и вложения должны сохраняться вместе с базой. Без прежних ключей сервер не сможет прочитать защищённые реквизиты, TOTP-секреты и файлы. На Linux ключи Data Protection внутри тома не защищаются Windows DPAPI. Защитите доступ и резервные копии тома средствами хоста или настройте внешнюю защиту ключей для своего окружения.

Обычная остановка сохраняет тома

```sh
docker compose --profile app --profile workers down
```

Не добавляйте -v, если необходимо сохранить данные. Перед обновлением сделайте согласованную резервную копию PostgreSQL, ключей и вложений, затем соберите новые образы и повторите up -d. Для отдельного применения миграций можно выполнить docker compose run --rm migrate.

Документация Docker подтверждает использование [профилей](https://docs.docker.com/compose/how-tos/profiles/) и [зависимостей готовности](https://docs.docker.com/compose/how-tos/startup-order/).

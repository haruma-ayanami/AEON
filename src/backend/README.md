# AEON API

[Быстрый локальный запуск всего приложения](../../../README.md) · [P2P и внутренние расчёты](AEON.Api/Trading/README.md) · [Веб-клиент](../web/README.md)

Сервер использует ASP.NET Core 10, EF Core 10 и PostgreSQL 16+. Запускайте команды PowerShell из корня AEON. Понадобятся .NET SDK 10 и dotnet-ef 10. Установить инструмент можно командой `dotnet tool install --global dotnet-ef --version 10.0.12`.

## Локальная база

Выберите один вариант. Для установленного PostgreSQL укажите отдельную базу AEON. Пользователю базы потребуются права на создание схем и расширения citext. Если базы ещё нет, создайте её под своим пользователем PostgreSQL.

```powershell
$env:ConnectionStrings__Aeon = Read-Host 'Строка подключения к PostgreSQL' -MaskInput
```

Пример формата — `Host=127.0.0.1;Port=5432;Database=aeon;Username=aeon;Password=...`. Параметр -MaskInput требует PowerShell 7.1+.

Для Docker Compose используйте отдельный экземпляр на порту 55432. При повторном запуске вводите тот же пароль из букв и цифр, который задали при создании тома.

```powershell
$env:AEON_DB_PASSWORD = Read-Host 'Пароль локальной базы' -MaskInput
docker compose up -d --wait postgres
$env:ConnectionStrings__Aeon = "Host=127.0.0.1;Port=55432;Database=aeon;Username=aeon;Password=$env:AEON_DB_PASSWORD"
```

## Миграция и запуск

В том же окне выполните

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project src/backend/AEON.Infrastructure --startup-project src/backend/AEON.Api
dotnet run --project src/backend/AEON.Api
```

Сервер слушает http://127.0.0.1:5180. В Development доступна [спецификация OpenAPI](http://127.0.0.1:5180/openapi/v1.json). Маршрут `GET /health/live` проверяет процесс, `GET /health/ready` проверяет подключение и отсутствие ожидающих миграций.

## Работа с API

Базовый путь — `/api/v1`. Тела запросов передаются в JSON. Для защищённых маршрутов нужен заголовок `Authorization: Bearer <accessToken>`.

| Метод и путь | Данные и результат |
|---|---|
| POST /auth/register | `{"email":"demo@example.org","nickname":"demo_1","password":"<пароль от 12 до 128 символов>","acceptedTerms":true}` → 202. Никнейм содержит от 3 до 32 латинских букв, цифр или знаков подчёркивания. |
| POST /auth/confirm | `{"token":"<код из письма>"}` → 204. Код действует 30 минут. |
| POST /auth/resend | Поля email и password. Повторная отправка для неподтверждённой учётной записи, в том числе после сбоя SMTP. |
| POST /auth/login | Поля email и password → accessToken, expiresAt, refreshToken, refreshExpiresAt. После пяти неверных паролей вход блокируется на 15 минут. |
| POST /auth/refresh | `{"refreshToken":"<текущий токен>"}` → новая пара. Предыдущая пара перестаёт действовать. |
| POST /auth/logout | Требует авторизации. Отзывает текущую сессию. |
| GET /me | Профиль текущего пользователя. |
| GET /assets | Публичный каталог. Миграция добавляет ETH в тестовой сети ETH_SEPOLIA. |
| POST /wallets | `{"networkId":1,"label":"Sepolia"}` → 201 и ссылка на созданную запись. |
| GET /wallets | Кошельки текущего пользователя. |
| GET /wallets/{id} | Свой кошелёк. Для чужого или неизвестного идентификатора возвращается 404. |

В Development без SMTP письмо сохраняется в `%LOCALAPPDATA%\AEON\maildrop\<userId>.txt`. Первая строка содержит адрес, вторая — код. Ключ подписи JWT в этом режиме генерируется при запуске, если не задан явно. Access-токен действует до 10 минут, сессия — до 14 дней с момента входа. На маршрутах авторизации действует общий лимит в 20 запросов за минуту на IP.

Вне Development задайте `Jwt__Key` (случайный ключ от 32 байт в Base64), `Smtp__Host`, `Smtp__From`, `Smtp__User`, `Smtp__Password` и при необходимости `Smtp__Port` (587 по умолчанию, STARTTLS). Настройте HTTPS и постоянное хранилище ключей ASP.NET Data Protection для подтверждения почты.

## Адреса и баланс тестовых сетей EVM

Для существующей базы повторите команду `dotnet ef database update` из раздела запуска. Миграция `SepoliaPortfolio` добавляет таблицы адресов, остатков, транзакций и переводов. API и фоновый процесс используют одну базу.

Перед запуском API укажите в `Ethereum__Origin` адрес клиентского приложения, например `https://app.example.org`. Это значение включается в подписываемое сообщение. В Development по умолчанию используется `http://127.0.0.1:5180`. Для локального клиента с другим портом укажите его фактический origin.

### Привязка адреса

Все маршруты ниже требуют Bearer-токен. Создайте кошелёк в сети `ETH_SEPOLIA`, `POLYGON_AMOY` или `BSC_TESTNET` и используйте его идентификатор. Доступные networkId, chainId, nativeSymbol и explorerTxUrl возвращает `GET /api/v1/assets`. Базовый путь для таблицы — `/api/v1/wallets/{walletId}/addresses`.

| Метод и суффикс | Действие |
|---|---|
| POST `/challenge` | Передайте `{"address":"0x..."}`. Ответ содержит `message`, `token` и `expiresAt`. Запрос действует пять минут. |
| POST без суффикса | Передайте `{"token":"...","signature":"0x..."}`. В ответе 201 вернётся `addressId`. Некорректная подпись или просроченный запрос дают 400, повторная привязка адреса в той же сети даёт 409. |
| GET без суффикса | Список подтверждённых адресов и последний баланс каждого. До первого чтения сети `balance` равен `null`. |
| GET `/{addressId}/transfers?offset=0&limit=25` | Прямые переводы ETH, начиная с последних. Направление — `IN`, `OUT` или `SELF`. Размер страницы от 1 до 100. |

Пример для клиента с подключённым расширением Ethereum. В `challenge` передайте ответ первого запроса, в `address` — выбранный пользователем адрес. В кошельке должна быть выбрана сеть Sepolia. Подписывается точный текст сообщения с переводами строк.

```js
async function signAddress(challenge, address) {
  const bytes = new TextEncoder().encode(challenge.message);
  const hex = "0x" + Array.from(bytes, b => b.toString(16).padStart(2, "0")).join("");
  const signature = await window.ethereum.request({
    method: "personal_sign", params: [hex, address]
  });
  return { token: challenge.token, signature };
}
```

Формат сообщения основан на [ERC-4361](https://eips.ethereum.org/EIPS/eip-4361). Поддерживаются внешние аккаунты (EOA). Приложение проверяет подпись и связывает запрос с пользователем и кошельком. Приватные ключи и seed-фразы остаются на стороне клиента.

### Фоновая синхронизация

Откройте второе окно PowerShell в корне AEON и задайте ту же строку подключения, что у API. Понадобится RPC Sepolia с поддержкой `finalized` и [запроса баланса по хэшу блока](https://eips.ethereum.org/EIPS/eip-1898).

```powershell
$env:ConnectionStrings__Aeon = Read-Host 'Строка подключения к базе AEON' -MaskInput
$env:Ethereum__RpcUrl = Read-Host 'HTTPS URL узла Sepolia' -MaskInput
dotnet run --project src/backend/AEON.Worker
```

Сканер проверяет chain ID 11155111. Первая синхронизация получает баланс на последнем финализированном блоке и начинает историю с этого блока включительно. Поля `firstBlock`, `blockNumber` и `updatedAt` показывают охват истории и свежесть баланса. Суммы в ETH сериализуются строками для сохранения точности. При остановке процесса API продолжает отдавать последнее сохранённое состояние.

Сканер обрабатывает до 16 блоков за раз, сверяет хэши соседних блоков и проверяет успешность транзакций по квитанциям. При расхождении цепочки с сохранённой точкой синхронизации запись останавливается до восстановления согласованности RPC. Между опросами актуальной сети проходит 15 секунд. Финализация в самой сети добавляет задержку.

История учитывает прямые нативные переводы через поле `value` и события `Transfer` зарегистрированных ERC-20. Внутренние вызовы контрактов, комиссии, создание контрактов и операции до первого блока в историю не входят. Поэтому сумма переводов может отличаться от наблюдаемого баланса. Веб-клиент подписывает и отправляет сетевые транзакции через расширение. P2P и внутренний эскроу описаны в документации торгового модуля.

### Токены и другие сети

Администратор добавляет токен через `POST /api/v1/admin/tokens` с телом `{"networkId":1,"contractAddress":"0x..."}`. API проверяет chain ID, наличие кода, name, symbol, decimals и ABI balanceOf. Допустимая точность от 0 до 18 знаков. Тикер уникален в сети. Сумма, которую невозможно точно сохранить в decimal, отклоняется без округления.

Для RPC сервер использует `Evm__RpcUrls__ETH_SEPOLIA`, `Evm__RpcUrls__POLYGON_AMOY`, `Evm__RpcUrls__BSC_TESTNET`. Для Sepolia сохраняется совместимость с `Ethereum__RpcUrl`. Worker запускается отдельно на каждую сеть с параметром `Ethereum__NetworkCode`. Значение по умолчанию — ETH_SEPOLIA. Быстрый локальный запуск автоматически запускает три процесса и завершает их при остановке API.

Адрес содержит массив `balances` с assetId, symbol, amount, firstBlock, blockNumber и updatedAt. До первого опроса amount равен null. Поле `balance` сохранено для нативного актива. История принимает `assetId`, пропуск параметра выбирает нативный актив этой сети. Ответы включают assetId, decimals, symbol и position. Позиция -1 означает нативный перевод, остальные значения — logIndex события ERC-20. Все суммы баланса и сетевых переводов возвращаются строками.

### Восстановление 2FA

`POST /api/v1/security/setup` принимает password и выдаёт secret, token, uri. Для включения отправьте password, token и code в `POST /security/enable`. Ответ 200 содержит десять `recoveryCodes`, которые показываются только в этот момент. Все старые сеансы завершаются.

Один резервный код можно использовать вместо TOTP при входе или восстановлении пароля. Формат — четыре группы по пять hex-символов через дефис. Сервер хранит только SHA-256-хэши и удаляет использованный хэш в транзакции входа. Для замены всех кодов отправьте password и текущий TOTP или неиспользованный резервный код в `POST /security/backup`. Старые коды и сеансы перестают действовать.

SMTP по умолчанию требует STARTTLS. Для отдельного локального приёмника допускается `Smtp__EnableSsl=false` только в Development и с адресом 127.0.0.1, localhost или ::1. Это не включает возможность отправки незашифрованной почты во внешнюю сеть.

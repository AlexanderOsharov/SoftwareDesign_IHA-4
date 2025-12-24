# Online Store — Распределённая система обработки заказов

**Учебный проект по курсу «Конструирование программного обеспечения»**  
**Домашнее задание №4 — Асинхронное межсервисное взаимодействие**  
**НИУ ВШЭ, ФКН, Группа БПИ248**  
**Автор: Александр Ошаров** 

---

## 📌 Цель проекта

Разработать отказоустойчивую, масштабируемую систему обработки заказов для интернет-магазина с гарантией **exactly-once** списания средств при высокой нагрузке (сезон распродаж), используя шаблоны проектирования **Transactional Outbox/Inbox**, брокер сообщений **Kafka**, и **WebSocket-уведомления** для клиентов.

---

## ✅ Соответствие требованиям ТЗ

| № | Требование из ДЗ | Реализация | Подтверждение |
|---|------------------|------------|---------------|
| 1 | Микросервис **Orders Service**: создание, список, статус заказа | `OrderService` с REST API и SignalR Hub | `OrderController.cs`, `OrderStatusHub.cs` |
| 2 | Микросервис **Payments Service**: счёт, пополнение, баланс | `PaymentService` с REST API | `AccountController.cs` |
| 3 | **Transactional Outbox** в Order Service | Таблица `OrderOutboxMessages`, фоновый `OutboxPublisher` | `OutboxRepository.cs`, `OutboxPublisher.cs` |
| 4 | **Transactional Inbox + Outbox** в Payment Service | Таблицы `InboxMessages` и `PaymentOutboxMessages` | `InboxRepository.cs`, `OutboxRepository.cs` |
| 5 | **Exactly-once списание** | Атомарное списание в SQL: `UPDATE ... WHERE balance >= X` + проверка `messageId` в Inbox | `DelayedKafkaOrderEventConsumer.cs` |
| 6 | **At-least-once + идемпотентность** | Kafka + обработка по `MessageId` с `UNIQUE INDEX` | `InboxMessages(message_id) UNIQUE` |
| 7 | **WebSocket push-уведомления** | SignalR Hub в `OrderService` + подписка в `CliClient` | `SignalRService.cs`, `OrderStatusHub.cs` |
| 8 | **Postman-коллекция** | В папке `postman/` | `online-store.postman_collection.json` |
| 9 | **Docker + docker-compose** | Полностью контейнеризованный стек | `docker-compose.yml` |
|10| **Функциональность CLI-клиента** | Создание заказов, управление, уведомления, экспорт | `CliClient/Program.cs` |

---

## 🏗 Архитектура системы

### Схема взаимодействия

```mermaid
graph LR
    A[CliClient / Postman] -->|HTTP| B(API Gateway)
    B -->|HTTP| C[OrderService]
    C -->|Kafka: order-events| D[PaymentService]
    D -->|SQL/EF Core| E[(PostgreSQL)]
    D -->|Kafka: payment-events| C
    C -->|SignalR WebSocket| A
    C -->|SQL/EF Core| E
```

### Описание компонентов

| Компонент | Ответственность | Технологии |
|-----------|------------------|------------|
| **API Gateway** | Роутинг, health-checks, retry-политики, агрегация | .NET Minimal APIs, Polly, HttpClient |
| **OrderService** | Хранение заказов, публикация событий, обработка результатов оплаты, WebSocket-уведомления | EF Core, SignalR, Kafka Producer/Consumer |
| **PaymentService** | Управление балансами, идемпотентная обработка оплаты, компенсация | EF Core, Kafka Consumer, Retry-механизмы |
| **Kafka (Redpanda)** | Надёжная доставка `OrderCreated` → `PaymentResult` | Redpanda (Kafka-совместимый) |
| **PostgreSQL** | Хранилище заказов и счетов | Таблицы: `Orders`, `Accounts`, `Inbox/Outbox` |
| **CliClient** | CLI для пользователя: создание заказов, подписка на статусы, уведомления | SignalR Client, JsonSerializer, ANSI-терминал |

---

## 🛠 Гарантии надёжности

### Exactly-once при списании
- Списание происходит в рамках одной SQL-транзакции:  
  ```sql
  UPDATE "Accounts" SET "Balance" = "Balance" - @Amount 
  WHERE "UserId" = @UserId AND "Balance" >= @Amount;
  ```
- Если баланс < суммы — транзакция не меняет данные.
- Результат не зависит от повторной доставки благодаря `InboxMessages(message_id) UNIQUE`.

### Идемпотентность
- Каждое входящее Kafka-сообщение содержит уникальный `Key = MessageId`.
- PaymentService проверяет наличие `message_id` в `InboxMessages` до обработки.
- При дубликате — сообщение игнорируется без побочных эффектов.

### Атомарность операций
- **Create Order**: добавление в `Orders` + запись в `OrderOutboxMessages` — в одной EF Core-транзакции.
- **Process Payment**: списание + запись в `Inbox` — в одной транзакции с SQL-блокировкой (`FOR UPDATE`).

### Отказоустойчивость
- **Kafka Consumer** использует `EnableAutoCommit = false` → commit только после **полной обработки**.
- **Retry-механизмы**: `PaymentRetryService` перепроверяет заказы в статусе `WaitingForFunds`.
- **Compensation Service**: обрабатывает события компенсации (в будущем — отмена заказа).

---

## 🚀 Запуск проекта

### Предварительные требования
- Docker Engine ≥ 24.0
- Docker Compose ≥ 2.20
- (Опционально) .NET 9 SDK — для локального запуска CLI

### Пошаговая инструкция
```bash
# 1. Клонирование
https://github.com/AlexanderOsharov/SoftwareDesign_IHA-4.git

# 2. Запуск инфраструктуры
docker-compose up -d

# 3. Ожидание инициализации (журналы):
#    - PostgreSQL: «database system is ready to accept connections»
#    - Kafka: «cluster health»
#    - Order/Payment: «Migrations applied»

# 4. Запуск CLI-клиента
docker-compose run --rm cli-client
# Или локально (если .NET установлен):
#   cd CliClient && dotnet run

# 5. Использование Postman
#   - Импортировать коллекцию из postman/
#   - Установить переменные: user_id, amount
#   - Выполнить «Create Order»
```

### Порты и эндпоинты

| Сервис | URL | Описание |
|--------|-----|----------|
| API Gateway | `http://localhost:8080` | Единая точка входа |
| OrderService Swagger | `http://localhost:8081/swagger` | Документация API |
| PaymentService Health | `http://localhost:8082/health/ready` | Проверка готовности |
| SignalR Hub | `ws://localhost:8081/hubs/orderstatus` | Подписка на статусы |
| PostgreSQL | `localhost:5432` | База данных (user: `storeuser`) |

---

## 🧪 Тестирование сценариев

### Успешная оплата
1. Пополнить баланс: `POST /topup { userId, amount: 5000 }`
2. Создать заказ: `POST /orders { userId, amount: 2000 }`
3. Наблюдать: статус → `Finished`, баланс → 3000.

### Неудачная оплата + повтор
1. Создать заказ на 5000 при балансе 1000 → статус `WaitingForFunds`
2. Пополнить на 5000 → автоматическая оплата через 15 сек (`PaymentRetryService`)
3. Статус → `Finished`

### Дубликат сообщения
- Отправить то же `OrderCreated`-событие дважды → списание произойдёт **один раз**.

---

## 📁 Структура проекта

```text
OnlineStore/
├── ApiGateway/           # Роутинг, агрегация, health-checks
├── OrderService/         # Заказы, Outbox, SignalR, Kafka-консьюмеры
├── PaymentService/       # Счета, Inbox, компенсация, retry
├── CliClient/            # CLI с интерфейсом, подписками, уведомлениями
├── postman/              # Коллекция Postman с переменными
├── postgres/init.sql     # Инициализация БД с idempotent-скриптами
├── docker-compose.yml    # Оркестрация всех сервисов
├── .env                  # Переменные окружения (подключение к БД/Kafka)
└── README.md             # Данный файл
```

---

## 📚 Используемые технологии и пакеты

| Категория | Технология | Версия |
|-----------|------------|--------|
| Язык | C# | 13 |
| Фреймворк | .NET | 9.0 |
| ORM | Entity Framework Core | 9.0.0 |
| Брокер | Redpanda (Kafka-compatible) | v24.2.2 |
| База данных | PostgreSQL | 16 |
| WebSocket | SignalR | 9.0.0 |
| Логирование | Serilog | 9.0.0 |
| Kafka-клиент | Confluent.Kafka | 2.4.0 |
| Retry-логика | Polly | 8.4.1 |

---

## 📝 Заключение

Реализованная система удовлетворяет **всем требованиям ДЗ‑4**, включая:
- корректное применение паттернов **Transactional Outbox/Inbox**,
- гарантию **exactly-once** при списании средств,
- поддержку **real-time уведомлений** через WebSocket,
- **полную контейнеризацию** и **готовность к production-развёртыванию**.

Проект структурирован в соответствии с **принципами чистой архитектуры**, легко расширяем и пригоден для дальнейшей модификации (например, добавление складского учёта или email-уведомлений).
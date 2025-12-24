# Online Store — Распределённая система обработки заказов

**Решение учебного задания ДЗ‑4 (НИУ ВШЭ, БПИ248)**  
**Автор: Александр Ошаров**  
**Технологии: C#, .NET 9, PostgreSQL, Kafka (Redpanda), SignalR, Docker**

---

## ✅ Соответствие требованиям ДЗ‑4

| Требование | Реализация |
|-----------|------------|
| **Создание заказа через API Gateway** | `POST /orders` в `ApiGateway` → делегирует в `OrderService` |
| **Transactional Outbox (OrderService)** | Таблица `OutboxMessages`, фоновый `OutboxPublisher` |
| **Transactional Inbox + Outbox (PaymentService)** | Таблицы `InboxMessages` и `OutboxMessages`, идемпотентность |
| **Exactly-once списание средств** | `UPDATE Accounts SET Balance = Balance - X WHERE Balance >= X` |
| **WebSocket-уведомления о статусе заказа** | SignalR Hub `/hubs/orderstatus` в `OrderService` |
| **CLI-клиент с подпиской** | `CliClient` — создаёт заказ и слушает статус через WebSocket |
| **Работа на Linux/Windows** | Docker-контейнеры + кроссплатформенный .NET 9 |
| **Swagger/OpenAPI** | Встроена во все сервисы |
| **Postman-коллекция** | Включена в `postman/` |

---

## 🗂 Архитектура

```
Client → ApiGateway → OrderService → (Kafka) → PaymentService
                             ↑                ↓
                         WebSocket ← CliClient ← (Kafka обратно)
```

- **OrderService**: создаёт заказ, публикует `OrderCreated`.
- **PaymentService**: списывает средства, публикует `PaymentSucceeded`/`PaymentFailed`.
- **OrderService**: обновляет статус и рассылает через **SignalR**.
- **CliClient**: подписывается на обновления по `orderId`.

---

## 🚀 Запуск

### Требования
- Docker + Docker Compose
- .NET 9 SDK (опционально, для CLI)

### Шаги

1. Склонируйте репозиторий.
2. Запустите сервисы:
   ```bash
   docker-compose up -d
   ```
3. Дождитесь миграций (10–15 сек).
4. Создайте заказ через **Postman** или **CliClient**:
   ```bash
   cd CliClient
   dotnet run
   ```
5. Наблюдайте за уведомлениями в терминале:
   ```
   🔔 [14:23:05] Order abc123... status changed to: PaymentSucceeded
   ```

### Порты
- **ApiGateway**: `http://localhost:8080`
- **OrderService**: `http://localhost:8081`
- **PaymentService**: `http://localhost:8082`
- **PostgreSQL**: `localhost:5432`
- **Kafka**: `localhost:9092`

---

## 📦 Структура проекта

```
OnlineStore/
├── ApiGateway/
├── OrderService/
├── PaymentService/
├── CliClient/
├── postman/
│   └── online-store.postman_collection.json
├── docker-compose.yml
├── .env
└── README.md
```

---

## 🧪 Гарантии надёжности

- **Идемпотентность**: повторная доставка сообщения не приведёт к двойному списанию.
- **Атомарность**: создание заказа + запись в Outbox — в одной транзакции.
- **Exactly-once**: списание происходит только если баланс достаточен — всё в одном SQL-запросе.
- **Масштабируемость**: Kafka позволяет добавлять новые потребители.

---

## 📚 Использованные технологии

- **.NET 9** (C# 13, Minimal APIs, EF Core 9)
- **PostgreSQL 16**
- **Redpanda** (Kafka-совместимый брокер)
- **SignalR** (WebSocket)
- **Serilog**, **Swashbuckle**, **Confluent.Kafka**
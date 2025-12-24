-- Создание расширения для UUID если не существует
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- Проверка существования таблиц и создание если их нет
DO $$
BEGIN
    -- Создание таблицы заказов если не существует
    IF NOT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename = 'orders') THEN
        CREATE TABLE orders (
            id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
            user_id UUID NOT NULL,
            amount DECIMAL(18,2) NOT NULL,
            status VARCHAR(50) NOT NULL DEFAULT 'Created',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            updated_at TIMESTAMP WITH TIME ZONE
        );
        CREATE INDEX idx_orders_user_id ON orders(user_id);
    END IF;

    -- Создание таблицы outbox сообщений для заказов если не существует
    IF NOT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename = 'orderoutboxmessages') THEN
        CREATE TABLE orderoutboxmessages (
            id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
            event_type VARCHAR(100) NOT NULL,
            payload TEXT NOT NULL,
            occurred_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            dispatched_at TIMESTAMP WITH TIME ZONE
        );
        CREATE INDEX idx_orderoutbox_dispatched ON orderoutboxmessages(dispatched_at);
    END IF;

    -- Создание таблицы аккаунтов если не существует
    IF NOT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename = 'accounts') THEN
        CREATE TABLE accounts (
            user_id UUID PRIMARY KEY,
            balance DECIMAL(18,2) NOT NULL DEFAULT 1000.00,
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );
    END IF;

    -- Создание таблицы inbox сообщений если не существует
    IF NOT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename = 'inboxmessages') THEN
        CREATE TABLE inboxmessages (
            id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
            message_id VARCHAR(255) NOT NULL,
            event_type VARCHAR(100) NOT NULL,
            payload TEXT NOT NULL,
            processed_at TIMESTAMP WITH TIME ZONE
        );
        CREATE UNIQUE INDEX idx_inbox_message_id ON inboxmessages(message_id);
    END IF;

    -- Создание таблицы outbox сообщений для платежей если не существует
    IF NOT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename = 'paymentoutboxmessages') THEN
        CREATE TABLE paymentoutboxmessages (
            id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
            event_type VARCHAR(100) NOT NULL,
            payload TEXT NOT NULL,
            occurred_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            dispatched_at TIMESTAMP WITH TIME ZONE
        );
        CREATE INDEX idx_paymentoutbox_dispatched ON paymentoutboxmessages(dispatched_at);
    END IF;
END $$;
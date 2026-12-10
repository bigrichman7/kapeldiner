import { useEffect, useState } from 'react';
import { api } from '../api';
import { PageFrame } from '../App';
import type { EmailDeliveryLogEntry } from '../types';
import { EmptyState, ErrorMessage, Loading } from '../ui';

function todayInMoscow() {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Europe/Moscow',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(new Date());
  const value = (type: string) => parts.find((part) => part.type === type)?.value ?? '';
  return `${value('year')}-${value('month')}-${value('day')}`;
}

function formatTime(value: string) {
  return new Intl.DateTimeFormat('ru-RU', {
    timeZone: 'Europe/Moscow',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  }).format(new Date(value));
}

export function EmailDeliveryLogPage() {
  const [date, setDate] = useState(todayInMoscow);
  const [entries, setEntries] = useState<EmailDeliveryLogEntry[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    api<EmailDeliveryLogEntry[]>(
      `/api/admin/email-delivery-log?date=${encodeURIComponent(date)}`,
    ).then((value) => {
      if (active) setEntries(value);
    }).catch((reason: unknown) => {
      if (active) setError(reason);
    }).finally(() => {
      if (active) setLoading(false);
    });
    return () => { active = false; };
  }, [date]);

  return (
    <PageFrame title="Лог отправки писем" description="Технический журнал доставки электронных писем.">
      <section className="panel email-log-panel">
        <div className="email-log-toolbar">
          <label className="field email-log-date">
            <span>Дата</span>
            <input type="date" value={date} onChange={(event) => setDate(event.target.value)} />
          </label>
        </div>
        {loading ? <Loading /> : Boolean(error) ? <ErrorMessage error={error} /> : entries.length === 0 ? (
          <EmptyState title="Отправок за выбранный день нет" />
        ) : (
          <div className="table-wrap">
            <table className="email-log-table">
              <thead><tr><th>Время</th><th>Статус</th><th>Сообщение</th><th>Пользователь</th><th>Email</th></tr></thead>
              <tbody>
                {entries.map((entry) => (
                  <tr key={entry.id} className={entry.succeeded ? 'email-log-success' : 'email-log-failure'}>
                    <td>{formatTime(entry.sentAt)}</td>
                    <td><strong>{entry.succeeded ? 'Успешно' : 'Ошибка'}</strong></td>
                    <td>{entry.subject}{!entry.succeeded && entry.errorMessage && <small className="email-log-error">{entry.errorMessage}</small>}</td>
                    <td>{entry.recipientName}</td>
                    <td>{entry.recipientEmail}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </PageFrame>
  );
}

import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api';
import { PageFrame } from '../App';
import type { QuotaTemplate, UserProfile } from '../types';
import { Alert, Button, EmptyState, ErrorMessage, FieldError, Loading } from '../ui';

export function QuotaTemplatesPage() {
  const [templates, setTemplates] = useState<QuotaTemplate[]>([]);
  const [users, setUsers] = useState<UserProfile[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [success, setSuccess] = useState('');
  const [editingId, setEditingId] = useState('');
  const [name, setName] = useState('');
  const [items, setItems] = useState<Array<{ userId: string; availableSeats: string }>>([]);

  async function load() {
    setError(null);
    try {
      const [templateList, userList] = await Promise.all([
        api<QuotaTemplate[]>('/api/admin/quota-templates'),
        api<UserProfile[]>('/api/admin/users'),
      ]);
      setTemplates(templateList);
      setUsers(userList.filter((user) => user.role === 'User'));
    } catch (reason) {
      setError(reason);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => { void load(); }, []);

  function resetForm() {
    setEditingId('');
    setName('');
    setItems([]);
    setSuccess('');
  }

  function beginEdit(template: QuotaTemplate) {
    setEditingId(template.templateId);
    setName(template.name);
    setItems(template.items.map((item) => ({
      userId: item.userId,
      availableSeats: String(item.availableSeats),
    })));
    setSuccess('');
    setError(null);
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    setSuccess('');
    try {
      const body = {
        name: name.trim(),
        items: items
          .filter((item) => item.userId)
          .map((item) => ({ userId: item.userId, availableSeats: Number(item.availableSeats) })),
      };
      if (editingId) {
        await api(`/api/admin/quota-templates/${editingId}`, { method: 'PUT', body: JSON.stringify(body) });
      } else {
        await api('/api/admin/quota-templates', { method: 'POST', body: JSON.stringify(body) });
      }
      resetForm();
      setSuccess('Шаблон квот сохранён.');
      await load();
    } catch (reason) {
      setError(reason);
    } finally {
      setBusy(false);
    }
  }

  async function deleteTemplate(template: QuotaTemplate) {
    if (!window.confirm(`Удалить шаблон «${template.name}»?`)) return;
    setError(null);
    try {
      await api(`/api/admin/quota-templates/${template.templateId}`, { method: 'DELETE' });
      if (editingId === template.templateId) resetForm();
      setSuccess('Шаблон квот удалён.');
      await load();
    } catch (reason) {
      setError(reason);
    }
  }

  const selectedUsers = new Set(items.map((item) => item.userId).filter(Boolean));

  return (
    <PageFrame title="Шаблоны квот" description="Создавайте наборы подразделений с квотами для повторного использования при создании мероприятий.">
      <div className="user-admin-layout">
        <section className="panel user-list-panel">
          <div className="section-heading">
            <div><h2>Шаблоны</h2><p className="muted">{templates.length} сохранённых шаблонов</p></div>
            <Button variant="secondary" onClick={resetForm}>Новый шаблон</Button>
          </div>
          {loading ? <Loading /> : Boolean(error) && templates.length === 0 ? <ErrorMessage error={error} /> : templates.length === 0 ? (
            <EmptyState title="Шаблонов пока нет">Создайте набор подразделений и квот для будущих мероприятий.</EmptyState>
          ) : (
            <div className="table-wrap">
              <table>
                <thead><tr><th>Название</th><th>Подразделения</th><th /></tr></thead>
                <tbody>
                  {templates.map((template) => (
                    <tr key={template.templateId}>
                      <td><strong>{template.name}</strong></td>
                      <td>{template.items.map((item) => `${item.name ?? item.login ?? item.userId}: ${item.availableSeats}`).join('; ')}</td>
                      <td><div className="row-actions">
                        <Button variant="quiet" onClick={() => beginEdit(template)}>Изменить</Button>
                        <Button variant="quiet" onClick={() => void deleteTemplate(template)}>Удалить</Button>
                      </div></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
        <aside className="panel user-form-panel">
          <p className="eyebrow">{editingId ? 'РЕДАКТИРОВАНИЕ' : 'НОВЫЙ НАБОР'}</p>
          <h2>{editingId ? 'Шаблон квот' : 'Создать шаблон'}</h2>
          {Boolean(error) && <><ErrorMessage error={error} /><FieldError error={error} /></>}
          {success && <Alert variant="success">{success}</Alert>}
          <form className="form-stack" onSubmit={submit}>
            <label className="field"><span>Название шаблона</span><input required maxLength={100} value={name} onChange={(event) => setName(event.target.value)} /></label>
            <div className="section-heading">
              <div><h3>Подразделения</h3></div>
              <Button type="button" variant="secondary" onClick={() => setItems([...items, { userId: '', availableSeats: '1' }])}>Добавить</Button>
            </div>
            {items.map((item, index) => (
              <div className="quota-editor" key={`${index}-${item.userId}`}>
                <label className="field"><span className="sr-only">Пользователь</span>
                  <select required value={item.userId} onChange={(event) => setItems(items.map((value, i) => i === index ? { ...value, userId: event.target.value } : value))}>
                    <option value="">Выберите пользователя</option>
                    {users.filter((user) => !selectedUsers.has(user.id) || user.id === item.userId).map((user) =>
                      <option key={user.id} value={user.id}>{user.name} · {user.login}</option>)}
                  </select>
                </label>
                <label className="field"><span className="sr-only">Количество мест</span>
                  <input type="number" min="1" max="643" required value={item.availableSeats} onChange={(event) => setItems(items.map((value, i) => i === index ? { ...value, availableSeats: event.target.value } : value))} />
                </label>
                <Button type="button" variant="quiet" aria-label="Убрать из шаблона" onClick={() => setItems(items.filter((_, i) => i !== index))}>Убрать</Button>
              </div>
            ))}
            {items.length === 0 && <p className="helper-text">Добавьте подразделения и количества квот.</p>}
            <div className="form-actions">
              {editingId && <Button type="button" variant="secondary" onClick={resetForm}>Отмена</Button>}
              <Button type="submit" disabled={busy}>{busy ? 'Сохраняем…' : editingId ? 'Сохранить шаблон' : 'Создать шаблон'}</Button>
            </div>
          </form>
        </aside>
      </div>
    </PageFrame>
  );
}

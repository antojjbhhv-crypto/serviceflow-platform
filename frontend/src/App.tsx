import { useEffect, useMemo, useState } from 'react';
import { api, login, logout } from './api';
import type {
  Asset,
  AuditLog,
  Customer,
  Dashboard,
  EquipmentModel,
  Part,
  Reservation,
  ServiceRequest,
  Technician,
  WorkOrder
} from './types';

type Tab = 'dashboard' | 'customers' | 'assets' | 'requests' | 'orders' | 'parts' | 'audit';

const tabs: Array<{ id: Tab; label: string }> = [
  { id: 'dashboard', label: 'Dashboard' },
  { id: 'customers', label: 'Customers' },
  { id: 'assets', label: 'Equipment' },
  { id: 'requests', label: 'Requests' },
  { id: 'orders', label: 'Work orders' },
  { id: 'parts', label: 'Parts' },
  { id: 'audit', label: 'Audit' }
];

const tabRoles: Record<Tab, string[]> = {
  dashboard: ['Administrator', 'Dispatcher', 'Technician', 'WarehouseManager', 'Manager', 'Customer'],
  customers: ['Administrator', 'Dispatcher'],
  assets: ['Administrator', 'Dispatcher', 'Technician'],
  requests: ['Administrator', 'Dispatcher', 'Technician', 'Customer'],
  orders: ['Administrator', 'Dispatcher', 'Technician', 'WarehouseManager', 'Manager'],
  parts: ['Administrator', 'Dispatcher', 'Technician', 'WarehouseManager'],
  audit: ['Administrator', 'Manager']
};

export default function App() {
  const [authenticated, setAuthenticated] = useState<boolean | null>(null);
  const [roles, setRoles] = useState<string[]>([]);
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [tab, setTab] = useState<Tab>('dashboard');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [dashboard, setDashboard] = useState<Dashboard | null>(null);
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [assets, setAssets] = useState<Asset[]>([]);
  const [requests, setRequests] = useState<ServiceRequest[]>([]);
  const [orders, setOrders] = useState<WorkOrder[]>([]);
  const [parts, setParts] = useState<Part[]>([]);
  const [reservations, setReservations] = useState<Reservation[]>([]);
  const [audit, setAudit] = useState<AuditLog[]>([]);
  const [technicians, setTechnicians] = useState<Technician[]>([]);
  const [models, setModels] = useState<EquipmentModel[]>([]);
  const [technicianId, setTechnicianId] = useState('');
  const effectiveTechnicianId = technicianId || technicians[0]?.id || '';

  useEffect(() => {
    api<{ userId: string; roles?: string[] }>('/api/v1/auth/me')
      .then(me => {
        setRoles(me.roles ?? []);
        setAuthenticated(true);
      })
      .catch(() => setAuthenticated(false));
  }, []);

  useEffect(() => {
    if (authenticated) {
      void reload();
    }
  }, [authenticated, tab]);

  async function reload() {
    setError('');
    try {
      if (tab === 'dashboard') {
        setDashboard(await api<Dashboard>('/api/v1/dashboard'));
      }
      if (tab === 'customers') {
        setCustomers(await api<Customer[]>('/api/v1/customers?pageSize=100'));
      }
      if (tab === 'assets') {
        setAssets(await api<Asset[]>('/api/v1/assets?pageSize=100'));
        setCustomers(await api<Customer[]>('/api/v1/customers?pageSize=100'));
        setModels(await api<EquipmentModel[]>('/api/v1/equipment/models'));
      }
      if (tab === 'requests') {
        setRequests(await api<ServiceRequest[]>('/api/v1/requests?pageSize=100'));
        setCustomers(await api<Customer[]>('/api/v1/customers?pageSize=100'));
        setAssets(await api<Asset[]>('/api/v1/assets?pageSize=100'));
        setTechnicians(await api<Technician[]>('/api/v1/technicians'));
      }
      if (tab === 'orders') {
        setOrders(await api<WorkOrder[]>('/api/v1/work-orders?pageSize=100'));
        setParts(await api<Part[]>('/api/v1/parts'));
        setReservations(await api<Reservation[]>('/api/v1/reservations'));
      }
      if (tab === 'parts') {
        setParts(await api<Part[]>('/api/v1/parts'));
      }
      if (tab === 'audit') {
        setAudit(await api<AuditLog[]>('/api/v1/audit?pageSize=100'));
      }
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Request failed.');
    }
  }

  async function submitLogin(event: React.FormEvent) {
    event.preventDefault();
    setError('');
    setBusy(true);
    try {
      await login(userName, password);
      setAuthenticated(true);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Login failed.');
    } finally {
      setBusy(false);
    }
  }

  async function run(action: () => Promise<unknown>) {
    if (busy) {
      return;
    }

    setError('');
    setBusy(true);
    try {
      await action();
      await reload();
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Action failed.');
    } finally {
      setBusy(false);
    }
  }

  const visibleTabs = tabs.filter(item =>
    roles.length === 0 || tabRoles[item.id].some(role => roles.includes(role))
  );

  if (authenticated === null) {
    return <div className="center">Loading ServiceFlow…</div>;
  }

  if (!authenticated) {
    return (
      <div className="login">
        <form onSubmit={submitLogin}>
          <h1>ServiceFlow</h1>
          <p>Service center & equipment lifecycle</p>
          <label>
            User name
            <input value={userName} onChange={event => setUserName(event.target.value)} autoComplete="username" />
          </label>
          <label>
            Password
            <input
              type="password"
              value={password}
              onChange={event => setPassword(event.target.value)}
              autoComplete="current-password"
            />
          </label>
          {error && <div className="error">{error}</div>}
          <button type="submit" disabled={busy}>Sign in</button>
        </form>
      </div>
    );
  }

  return (
    <div className={busy ? 'app busy' : 'app'} aria-busy={busy}>
      <aside>
        <div className="brand">ServiceFlow</div>
        <div className="roles">{roles.join(', ')}</div>
        <nav>
          {visibleTabs.map(item => (
            <button
              key={item.id}
              className={tab === item.id ? 'active' : ''}
              onClick={() => setTab(item.id)}
            >
              {item.label}
            </button>
          ))}
        </nav>
        <button className="secondary" onClick={() => run(logout)}>Sign out</button>
      </aside>

      <main>
        <header>
          <h1>{visibleTabs.find(item => item.id === tab)?.label ?? tabs.find(item => item.id === tab)?.label}</h1>
          <button className="secondary" onClick={() => run(reload)}>Refresh</button>
        </header>
        {error && <div className="error">{error}</div>}

        {tab === 'dashboard' && dashboard && (
          <section className="cards">
            <Card label="Customers" value={dashboard.customers} />
            <Card label="Equipment" value={dashboard.assets} />
            <Card label="Open requests" value={dashboard.openRequests} />
            <Card label="Active work orders" value={dashboard.activeWorkOrders} />
            <Card label="Completed" value={dashboard.completedWorkOrders} />
            <Card label="Repair cost" value={`${dashboard.totalRepairCost.toFixed(2)} ₽`} />
          </section>
        )}

        {tab === 'customers' && (
          <section>
            <CustomerForm onCreate={payload => run(async () => {
              await api('/api/v1/customers', { method: 'POST', body: JSON.stringify(payload) });
            })} />
            <Table headers={['Name', 'Contact', 'Phone', 'Email', 'Status']}>
              {customers.map(customer => (
                <tr key={customer.id}>
                  <td>{customer.name}</td>
                  <td>{customer.contactPerson}</td>
                  <td>{customer.phone}</td>
                  <td>{customer.email}</td>
                  <td><span className={`badge ${customer.status.toLowerCase()}`}>{customer.status}</span></td>
                </tr>
              ))}
            </Table>
          </section>
        )}

        {tab === 'assets' && (
          <section>
            <AssetForm
              customers={customers}
              models={models}
              onCreate={payload => run(async () => {
                await api('/api/v1/assets', { method: 'POST', body: JSON.stringify(payload) });
              })}
            />
            <Table headers={['Equipment', 'Customer', 'Manufacturer', 'Serial', 'Location', 'Status']}>
              {assets.map(asset => (
                <tr key={asset.id}>
                  <td>{asset.name}</td>
                  <td>{asset.customerName}</td>
                  <td>{asset.manufacturer}</td>
                  <td>{asset.serialNumber}</td>
                  <td>{asset.location}</td>
                  <td><span className={`badge ${asset.status.toLowerCase()}`}>{asset.status}</span></td>
                </tr>
              ))}
            </Table>
          </section>
        )}

        {tab === 'requests' && (
          <section>
            <RequestForm
              customers={customers}
              assets={assets}
              onCreate={payload => run(async () => {
                await api('/api/v1/requests', { method: 'POST', body: JSON.stringify(payload) });
              })}
            />
            <label className="mini-form">
              Technician for new work orders
              <select
                value={effectiveTechnicianId}
                onChange={event => setTechnicianId(event.target.value)}
              >
                {technicians.length === 0 && <option value="">No active technicians</option>}
                {technicians.map(technician => (
                  <option key={technician.id} value={technician.id}>{technician.displayName}</option>
                ))}
              </select>
            </label>
            <Table headers={['Number', 'Customer', 'Equipment', 'Priority', 'Status', 'Actions']}>
              {requests.map(request => (
                <tr key={request.id}>
                  <td>{request.number}</td>
                  <td>{request.customerName}</td>
                  <td>{request.assetName}</td>
                  <td>{request.priority}</td>
                  <td><span className="badge">{request.status}</span></td>
                  <td className="actions">
                    {request.status === 'New' && (
                      <button onClick={() => run(async () => {
                        await api(`/api/v1/requests/${request.id}/triage`, { method: 'POST' });
                      })}>Triage</button>
                    )}
                    {request.status === 'Triaged' && (
                      <button
                        disabled={!effectiveTechnicianId}
                        onClick={() => run(async () => {
                          await api('/api/v1/work-orders', {
                            method: 'POST',
                            body: JSON.stringify({
                              serviceRequestId: request.id,
                              technicianId: effectiveTechnicianId
                            })
                          });
                        })}>Create order &amp; accept</button>
                    )}
                  </td>
                </tr>
              ))}
            </Table>
          </section>
        )}

        {tab === 'orders' && (
          <section>
            <Table headers={['Number', 'Customer', 'Equipment', 'Status', 'Estimate', 'Cost', 'Actions']}>
              {orders.map(order => (
                <tr key={order.id}>
                  <td>{order.number}</td>
                  <td>{order.customerName}</td>
                  <td>{order.assetName}</td>
                  <td><span className="badge">{order.status}</span></td>
                  <td>{order.estimateDecision}</td>
                  <td>{order.totalCost.toFixed(2)} ₽</td>
                  <td className="actions">
                    <OrderActions order={order} parts={parts} onAction={run} />
                  </td>
                </tr>
              ))}
            </Table>
            <h2>Reservations</h2>
            <Table headers={['Order', 'Part', 'Quantity', 'Status', '1C id', 'Actions']}>
              {reservations.map(reservation => {
                const canRelease = ['Reserved', 'PendingRelease', 'ReleaseFailed'].includes(reservation.status) ||
                  (reservation.status === 'Cancelled' && Boolean(reservation.externalReservationId));

                return (
                  <tr key={reservation.id}>
                    <td>{orders.find(order => order.id === reservation.workOrderId)?.number ?? reservation.workOrderId}</td>
                    <td>{reservation.partSku} — {reservation.partName}</td>
                    <td>{reservation.quantity}</td>
                    <td>{reservation.status}</td>
                    <td>{reservation.externalReservationId}</td>
                    <td>
                      {canRelease && (
                        <button onClick={() => run(async () => {
                          await api(`/api/v1/reservations/${reservation.id}/release`, { method: 'POST' });
                        })}>Release / retry</button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </Table>
          </section>
        )}

        {tab === 'parts' && (
          <section>
            <PartForm onCreate={payload => run(async () => {
              await api('/api/v1/parts', { method: 'POST', body: JSON.stringify(payload) });
            })} />
            <Table headers={['SKU', 'Name', 'Unit', 'Price']}>
              {parts.map(part => (
                <tr key={part.id}>
                  <td>{part.sku}</td>
                  <td>{part.name}</td>
                  <td>{part.unit}</td>
                  <td>{part.unitPrice.toFixed(2)} ₽</td>
                </tr>
              ))}
            </Table>
          </section>
        )}

        {tab === 'audit' && (
          <Table headers={['When', 'Action', 'Entity', 'Details']}>
            {audit.map(log => (
              <tr key={log.id}>
                <td>{new Date(log.createdAt).toLocaleString()}</td>
                <td>{log.action}</td>
                <td>{log.entityType}</td>
                <td>{log.details}</td>
              </tr>
            ))}
          </Table>
        )}
      </main>
    </div>
  );
}

function Card({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="card">
      <span>{label}</span>
      <strong>{value}</strong>
    </div>
  );
}

function Table({ headers, children }: { headers: string[]; children: React.ReactNode }) {
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr>{headers.map(header => <th key={header}>{header}</th>)}</tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}

function CustomerForm({ onCreate }: { onCreate: (payload: Record<string, string>) => void }) {
  const [name, setName] = useState('');
  const [contactPerson, setContactPerson] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [address, setAddress] = useState('');

  return (
    <form className="inline" onSubmit={event => {
      event.preventDefault();
      onCreate({ name, contactPerson, phone, email, address });
      setName('');
    }}>
      <input placeholder="Company name" value={name} onChange={event => setName(event.target.value)} required />
      <input placeholder="Contact person" value={contactPerson} onChange={event => setContactPerson(event.target.value)} />
      <input placeholder="Phone" value={phone} onChange={event => setPhone(event.target.value)} />
      <input placeholder="Email" value={email} onChange={event => setEmail(event.target.value)} />
      <input placeholder="Address" value={address} onChange={event => setAddress(event.target.value)} />
      <button type="submit">Add customer</button>
    </form>
  );
}

function AssetForm({
  customers,
  models,
  onCreate
}: {
  customers: Customer[];
  models: EquipmentModel[];
  onCreate: (payload: Record<string, unknown>) => void;
}) {
  const [customerId, setCustomerId] = useState('');
  const [equipmentModelId, setEquipmentModelId] = useState('');
  const [name, setName] = useState('');
  const [manufacturer, setManufacturer] = useState('');
  const [modelName, setModelName] = useState('');
  const [serialNumber, setSerialNumber] = useState('');
  const [location, setLocation] = useState('');
  const selectedModel = models.find(model => model.id === equipmentModelId);

  return (
    <form className="inline" onSubmit={event => {
      event.preventDefault();
      onCreate({
        customerId,
        equipmentModelId: equipmentModelId || null,
        name,
        manufacturer: manufacturer || selectedModel?.manufacturer || '',
        modelName: modelName || selectedModel?.modelName || '',
        serialNumber,
        purchasedOn: null,
        warrantyUntil: null,
        location,
        specifications: selectedModel?.specifications ?? ''
      });
      setName('');
      setSerialNumber('');
    }}>
      <select value={customerId} onChange={event => setCustomerId(event.target.value)} required>
        <option value="">Customer…</option>
        {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
      </select>
      <select value={equipmentModelId} onChange={event => setEquipmentModelId(event.target.value)}>
        <option value="">No catalog model…</option>
        {models.map(model => (
          <option key={model.id} value={model.id}>{model.manufacturer} — {model.modelName}</option>
        ))}
      </select>
      <input placeholder="Equipment name" value={name} onChange={event => setName(event.target.value)} required />
      <input placeholder="Manufacturer" value={manufacturer} onChange={event => setManufacturer(event.target.value)} />
      <input placeholder="Model" value={modelName} onChange={event => setModelName(event.target.value)} />
      <input placeholder="Serial number" value={serialNumber} onChange={event => setSerialNumber(event.target.value)} required />
      <input placeholder="Location" value={location} onChange={event => setLocation(event.target.value)} />
      <button type="submit">Register equipment</button>
    </form>
  );
}

function RequestForm({
  customers,
  assets,
  onCreate
}: {
  customers: Customer[];
  assets: Asset[];
  onCreate: (payload: Record<string, unknown>) => void;
}) {
  const [customerId, setCustomerId] = useState('');
  const [assetId, setAssetId] = useState('');
  const [description, setDescription] = useState('');
  const [priority, setPriority] = useState('Normal');
  const customerAssets = useMemo(
    () => assets.filter(asset => asset.customerId === customerId),
    [assets, customerId]
  );

  return (
    <form className="inline" onSubmit={event => {
      event.preventDefault();
      onCreate({ customerId, assetId, description, priority });
      setDescription('');
    }}>
      <select value={customerId} onChange={event => {
        setCustomerId(event.target.value);
        setAssetId('');
      }} required>
        <option value="">Customer…</option>
        {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
      </select>
      <select value={assetId} onChange={event => setAssetId(event.target.value)} required>
        <option value="">Equipment…</option>
        {customerAssets.map(asset => <option key={asset.id} value={asset.id}>{asset.name} ({asset.serialNumber})</option>)}
      </select>
      <input placeholder="Problem description" value={description} onChange={event => setDescription(event.target.value)} required />
      <select value={priority} onChange={event => setPriority(event.target.value)}>
        {['Low', 'Normal', 'High', 'Critical'].map(value => <option key={value}>{value}</option>)}
      </select>
      <button type="submit">Create request</button>
    </form>
  );
}

function PartForm({ onCreate }: { onCreate: (payload: Record<string, unknown>) => void }) {
  const [sku, setSku] = useState('');
  const [name, setName] = useState('');
  const [unit, setUnit] = useState('pcs');
  const [unitPrice, setUnitPrice] = useState('0');

  return (
    <form className="inline" onSubmit={event => {
      event.preventDefault();
      onCreate({ sku, name, unit, unitPrice: Number(unitPrice) });
      setSku('');
      setName('');
    }}>
      <input placeholder="SKU" value={sku} onChange={event => setSku(event.target.value)} required />
      <input placeholder="Part name" value={name} onChange={event => setName(event.target.value)} required />
      <input placeholder="Unit" value={unit} onChange={event => setUnit(event.target.value)} />
      <input type="number" min="0" step="0.01" value={unitPrice} onChange={event => setUnitPrice(event.target.value)} />
      <button type="submit">Add part</button>
    </form>
  );
}

function OrderActions({
  order,
  parts,
  onAction
}: {
  order: WorkOrder;
  parts: Part[];
  onAction: (action: () => Promise<unknown>) => void;
}) {
  const [diagnosis, setDiagnosis] = useState('');
  const [laborCost, setLaborCost] = useState('0');
  const [partsCost, setPartsCost] = useState('0');
  const [repairResult, setRepairResult] = useState('');
  const [warrantyDays, setWarrantyDays] = useState('90');
  const [partId, setPartId] = useState('');
  const [quantity, setQuantity] = useState('1');
  const [reworkReason, setReworkReason] = useState('');

  const post = (path: string, body?: unknown) => onAction(async () => {
    await api(path, {
      method: 'POST',
      body: body === undefined ? undefined : JSON.stringify(body)
    });
  });

  return (
    <div className="order-actions">
      {order.status === 'Draft' && <button onClick={() => post(`/api/v1/work-orders/${order.id}/diagnosis/start`)}>Start diagnosis</button>}
      {order.status === 'Diagnosis' && (
        <span className="mini-form">
          <input placeholder="Diagnosis" value={diagnosis} onChange={event => setDiagnosis(event.target.value)} />
          <input type="number" min="0" step="0.01" value={laborCost} onChange={event => setLaborCost(event.target.value)} />
          <input type="number" min="0" step="0.01" value={partsCost} onChange={event => setPartsCost(event.target.value)} />
          <button onClick={() => post(`/api/v1/work-orders/${order.id}/diagnosis`, {
            diagnosis,
            laborCost: Number(laborCost),
            partsCost: Number(partsCost)
          })}>Save estimate</button>
        </span>
      )}
      {order.status === 'AwaitingApproval' && (
        <>
          <button onClick={() => post(`/api/v1/work-orders/${order.id}/estimate/approve`)}>Approve</button>
          <button onClick={() => post(`/api/v1/work-orders/${order.id}/estimate/reject`)}>Reject</button>
        </>
      )}
      {(order.status === 'Approved' || order.status === 'WaitingParts') && (
        <button
          disabled={!order.technicianId}
          onClick={() => onAction(async () => {
            const startsAt = new Date();
            const endsAt = new Date(startsAt.getTime() + 60 * 60 * 1000);
            await api(`/api/v1/work-orders/${order.id}/appointments`, {
              method: 'POST',
              body: JSON.stringify({
                technicianId: order.technicianId,
                startsAt: startsAt.toISOString(),
                endsAt: endsAt.toISOString()
              })
            });
            await api(`/api/v1/work-orders/${order.id}/schedule/appointment`, {
              method: 'POST',
              body: JSON.stringify({ scheduledAt: startsAt.toISOString() })
            });
          })}>Schedule</button>
      )}
      {order.status === 'Scheduled' && <button onClick={() => post(`/api/v1/work-orders/${order.id}/start`)}>Start</button>}
      {order.status === 'InProgress' && (
        <span className="mini-form">
          <input placeholder="Repair result" value={repairResult} onChange={event => setRepairResult(event.target.value)} />
          <input type="number" min="0" value={warrantyDays} onChange={event => setWarrantyDays(event.target.value)} />
          <button onClick={() => post(`/api/v1/work-orders/${order.id}/complete`, {
            repairResult,
            warrantyDays: Number(warrantyDays)
          })}>Complete</button>
        </span>
      )}
      {order.status === 'QualityCheck' && (
        <>
          <button onClick={() => post(`/api/v1/work-orders/${order.id}/quality/pass`)}>Pass QC</button>
          <span className="mini-form">
            <input
              placeholder="Rework reason"
              value={reworkReason}
              onChange={event => setReworkReason(event.target.value)}
            />
            <button
              disabled={!reworkReason.trim()}
              onClick={() => post(`/api/v1/work-orders/${order.id}/quality/fail`, { reason: reworkReason })}
            >Rework</button>
          </span>
        </>
      )}
      {order.status === 'Completed' && <button onClick={() => post(`/api/v1/work-orders/${order.id}/deliver`)}>Deliver</button>}
      {order.status !== 'Delivered' && order.status !== 'Cancelled' && (
        <span className="mini-form">
          <select value={partId} onChange={event => setPartId(event.target.value)}>
            <option value="">Part…</option>
            {parts.map(part => <option key={part.id} value={part.id}>{part.sku}</option>)}
          </select>
          <input type="number" min="1" value={quantity} onChange={event => setQuantity(event.target.value)} />
          <button disabled={!partId} onClick={() => post(`/api/v1/work-orders/${order.id}/reservations`, {
            partId,
            quantity: Number(quantity)
          })}>Reserve</button>
        </span>
      )}
    </div>
  );
}

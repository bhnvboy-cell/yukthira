import http from 'k6/http';
import { check, group, sleep } from 'k6';

export const options = {
  scenarios: {
    mixed_erp_workload: {
      executor: 'ramping-arrival-rate',
      startRate: 50,
      timeUnit: '1s',
      preAllocatedVUs: 100,
      maxVUs: 500,
      stages: [
        { target: 250, duration: '1m' },
        { target: 1000, duration: '3m' },
        { target: 1000, duration: '5m' },
        { target: 0, duration: '1m' },
      ],
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500', 'p(99)<1200'],
  },
};

const BASE_URL = __ENV.BASE_URL;
const LOADTEST_ENVIRONMENT = __ENV.LOADTEST_ENVIRONMENT;
const TENANT_CREDENTIALS_JSON = __ENV.TENANT_CREDENTIALS_JSON;

export function setup() {
  if (!BASE_URL || !['local', 'ci', 'staging'].includes(LOADTEST_ENVIRONMENT)) {
    throw new Error('Set BASE_URL and LOADTEST_ENVIRONMENT to local, ci, or staging.');
  }

  if (__ENV.LOADTEST_ACKNOWLEDGE !== '1') {
    throw new Error('Set LOADTEST_ACKNOWLEDGE=1 to confirm this is a non-production target.');
  }

  if (!TENANT_CREDENTIALS_JSON) {
    throw new Error('Set TENANT_CREDENTIALS_JSON using a secret-managed multi-tenant fixture.');
  }

  const credentials = JSON.parse(TENANT_CREDENTIALS_JSON);
  if (!Array.isArray(credentials) || credentials.length < 2) {
    throw new Error('TENANT_CREDENTIALS_JSON must contain at least two tenant accounts.');
  }

  const tenantIds = new Set();
  const tenants = credentials.map((credential) => {
    if (!credential.tenantId || !credential.clientNumber || !credential.userId || !credential.password) {
      throw new Error('Each load-test account must include tenantId, clientNumber, userId, and password.');
    }

    if (tenantIds.has(credential.tenantId)) {
      throw new Error('Each load-test account must represent a distinct tenant.');
    }
    tenantIds.add(credential.tenantId);

    const res = http.post(
      `${BASE_URL}/api/auth/login`,
      JSON.stringify({
        clientNumber: credential.clientNumber,
        userId: credential.userId,
        password: credential.password,
        language: 'EN',
        system: 'PROD',
      }),
      { headers: { 'Content-Type': 'application/json' } }
    );
    check(res, { 'tenant setup login 200': (r) => r.status === 200 });
    if (res.status !== 200 || !res.json('accessToken')) {
      throw new Error('Load-test account authentication failed.');
    }

    return { tenantId: credential.tenantId, token: res.json('accessToken') };
  });

  return { tenants };
}

export default function (data) {
  const tenantIndex = (__VU - 1) % data.tenants.length;
  const tenant = data.tenants[tenantIndex];
  const headers = {
    'Content-Type': 'application/json',
    Authorization: `Bearer ${tenant.token}`,
  };
  const params = { headers, tags: { tenant_bucket: String(tenantIndex) } };
  const suffix = `T${tenantIndex}-${__VU}-${__ITER}`;

  group('1. Login & Profile', () => {
    const r = http.get(`${BASE_URL}/api/auth/user-profile`, params);
    check(r, { 'profile 200': (x) => x.status === 200 });
  });

  group('2. Material & Customer CRUD', () => {
    const mat = http.post(
      `${BASE_URL}/api/mm/material`,
      JSON.stringify({ code: `MAT-${suffix}`, name: `Load Material ${suffix}`, type: 'RAW', uom: 'KG', stock: 100, price: 12.5 }),
      params
    );
    check(mat, { 'material create 200': (x) => x.status === 200 });

    const cust = http.post(
      `${BASE_URL}/api/sd/customer`,
      JSON.stringify({ code: `CUST-${suffix}`, name: `Load Customer ${suffix}`, creditLimit: 50000, paymentTerms: 'Net 30' }),
      params
    );
    check(cust, { 'customer create 200': (x) => x.status === 200 });
  });

  group('3. O2C Flow (SO -> Delivery -> Billing)', () => {
    const so = http.post(
      `${BASE_URL}/api/sd/so`,
      JSON.stringify({ orderNumber: `SO-${suffix}`, customerName: 'Acme Corporation', amount: 1500, itemCount: 1, status: 'Confirmed' }),
      params
    );
    check(so, { 'so create 200': (x) => x.status === 200 });

    const del = http.post(
      `${BASE_URL}/api/sd/delivery`,
      JSON.stringify({ deliveryNumber: `DEL-${suffix}`, soNumber: `SO-${suffix}`, customerName: 'Acme Corporation', status: 'Delivered' }),
      params
    );
    check(del, { 'delivery create 200': (x) => x.status === 200 });

    const bill = http.post(
      `${BASE_URL}/api/sd/billing`,
      JSON.stringify({ documentNumber: `INV-${suffix}`, soNumber: `SO-${suffix}`, customerName: 'Acme Corporation', amount: 1500, status: 'Posted' }),
      params
    );
    check(bill, { 'billing create 200': (x) => x.status === 200 });
  });

  group('4. P2P Flow (PO -> GRN -> Invoice)', () => {
    const po = http.post(
      `${BASE_URL}/api/mm/po`,
      JSON.stringify({ poNumber: `PO-${suffix}`, vendorName: 'ABC Supplies Ltd.', itemName: 'Raw Material X', quantity: '10', amount: 550 }),
      params
    );
    check(po, { 'po create 200': (x) => x.status === 200 });

    const grn = http.post(
      `${BASE_URL}/api/mm/grn`,
      JSON.stringify({ grnNumber: `GRN-${suffix}`, poNumber: `PO-${suffix}`, materialName: 'Raw Material X', qtyReceived: '10', qtyAccepted: '10' }),
      params
    );
    check(grn, { 'grn create 200': (x) => x.status === 200 });
  });

  group('5. MRP Simulation', () => {
    const mrp = http.get(`${BASE_URL}/api/mrp/event-engine/status`, params);
    check(mrp, { 'mrp status 200': (x) => x.status === 200 });
  });

  group('6. GL Posting', () => {
    const gl = http.post(
      `${BASE_URL}/api/fi/finance/journal`,
      JSON.stringify({
        documentNumber: `GL-${suffix}`,
        entryDate: new Date().toISOString(),
        reference: 'LOADTEST',
        description: 'k6 load journal',
        lines: [
          { accountCode: '1200', debit: 100, credit: 0 },
          { accountCode: '2000', debit: 0, credit: 100 },
        ],
      }),
      params
    );
    check(gl, { 'gl post 200': (x) => x.status === 200 });
  });

  group('7. GraphQL Dashboard Query', () => {
    const gql = http.post(
      `${BASE_URL}/api/graphql`,
      JSON.stringify({ query: '{ materials(first: 20) { nodes { code name stock price } } }' }),
      params
    );
    check(gql, { 'graphql 200': (x) => x.status === 200 });
  });

  sleep(0.2);
}

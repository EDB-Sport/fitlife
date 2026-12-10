// Load test of the reserve call (#981, TO-BE-kontekst §5 and §8): MEMBERS members reserve one class session with
// CAPACITY seats at the same time, through the gateway. It creates accounts and a class session on the stack it runs
// against. What it measures and how to run it: tests/load/README.md.
import http from 'k6/http';
import { fail } from 'k6';
import exec from 'k6/execution';
import { Counter, Trend } from 'k6/metrics';

const MEMBERS = 100;
const CAPACITY = 20; // fewer than MEMBERS, so the class session fills up
const P95_LIMIT_MS = 2000; // TO-BE-kontekst §5: Booking answers under 2 s at peak load

export const options = {
  setupTimeout: '5m', // sign-up, log-in and joining, one member at a time
  scenarios: {
    // Every member is one virtual user that reserves once; they all start when setup is done
    reserve: { executor: 'per-vu-iterations', vus: MEMBERS, iterations: 1, maxDuration: '2m' },
  },
  // A crossed threshold fails the run. count>0 also fails a run that never got as far as counting
  thresholds: {
    reservations_made: ['count>0', `count<=${CAPACITY}`], // the 201 answers
    stored_reservations: ['count>0', `count<=${CAPACITY}`], // what the class session holds afterwards
    server_errors: ['count==0'], // a 5xx in setup or teardown stops that step instead, which fails the run too
    unexpected_answers: ['count==0'],
    'http_req_duration{name:reserve}': [`p(95)<${P95_LIMIT_MS}`],
    'http_reqs{name:reserve}': [`count==${MEMBERS}`],
  },
};

const reservationsMade = new Counter('reservations_made');
const storedReservations = new Counter('stored_reservations');
const serverErrors = new Counter('server_errors');
const unexpectedAnswers = new Counter('unexpected_answers');
// The only refusals allowed, by the problem's code: no seat left, or the save lost to another request twice (#245)
const refusals = {
  ClassSessionFull: new Counter('refused_class_session_full'),
  ConcurrentChange: new Counter('refused_concurrent_change'),
};
// When each reserve call was sent and answered (ms since 1970), for requests per second over the burst alone
const reserveSentAt = new Trend('reserve_sent_at');
const reserveAnsweredAt = new Trend('reserve_answered_at');

// The gateway's address and the demo Admin, as Newman in CI knows them (made-up values, deploy/compose/.env.example)
const environment = JSON.parse(open('../postman/environments/ci.postman_environment.json'));
const demo = (key) => environment.values.find((value) => value.key === key).value;
const baseUrl = demo('baseUrl');
const memberPassword = 'load-test-member'; // made up: the accounts live as long as the stack

// One request of setup or teardown. Any other status than the expected one stops the step, and the run fails
function call(method, path, expected, body, token) {
  const headers = {};
  if (body) headers['Content-Type'] = 'application/json';
  if (token) headers.Authorization = `Bearer ${token}`;
  const response = http.request(method, `${baseUrl}${path}`, body ? JSON.stringify(body) : null, { headers });
  if (response.status !== expected) {
    fail(`${method} ${path} answered ${response.status}, not ${expected}: ${response.body}`);
  }
  return response.json();
}

const logIn = (email, password) => call('POST', '/api/identity/tokens', 200, { email, password }).accessToken;

const classSchedule = () => call('GET', '/api/booking/class-sessions', 200);

// A class session of its own with CAPACITY seats, and MEMBERS new members, each signed up, logged in and joined
export function setup() {
  const admin = logIn(demo('adminEmail'), demo('adminPassword'));
  const seeded = classSchedule().find((session) => !session.isPersonalTraining);
  if (!seeded) fail('The class schedule is empty, so there is no centre and class type to schedule on.');
  const classSession = call('POST', '/api/booking/class-sessions', 201, {
    centerId: seeded.centerId,
    classTypeId: seeded.classTypeId,
    instructorName: 'Load test',
    startsAt: new Date(Date.now() + 3 * 24 * 60 * 60 * 1000).toISOString(), // inside the 4 weeks one can book
    durationMinutes: 60,
    capacity: CAPACITY,
  }, admin);

  const run = Date.now();
  const tokens = [];
  for (let member = 0; member < MEMBERS; member++) {
    const email = `load-${run}-${member}@fitlife.example`;
    call('POST', '/api/identity/accounts', 201, { email, password: memberPassword });
    const token = logIn(email, memberPassword);
    call('POST', '/api/membership/members', 201, null, token);
    tokens.push(token);
  }
  return { classSessionId: classSession.id, tokens };
}

// The problem's code; undefined when the body is no JSON, such as the gateway's own error page
function problemCode(response) {
  try {
    return response.json('code');
  } catch (error) {
    return undefined;
  }
}

export default function (data) {
  const token = data.tokens[exec.scenario.iterationInTest];
  reserveSentAt.add(Date.now());
  const response = http.post(`${baseUrl}/api/booking/class-sessions/${data.classSessionId}/reservations`, null, {
    headers: { Authorization: `Bearer ${token}` },
    tags: { name: 'reserve' },
  });
  reserveAnsweredAt.add(Date.now());

  if (response.status >= 500) serverErrors.add(1);
  if (response.status === 201) {
    reservationsMade.add(1);
    return;
  }
  const code = problemCode(response);
  if (response.status === 409 && refusals[code]) {
    refusals[code].add(1);
    return;
  }
  unexpectedAnswers.add(1);
  console.error(`Reserving answered ${response.status} ${response.body}`);
}

// The server's own count, read from the class schedule
export function teardown(data) {
  const classSession = classSchedule().find((session) => session.id === data.classSessionId);
  if (!classSession) fail(`The class schedule has no class session ${data.classSessionId}.`);
  storedReservations.add(classSession.capacity - classSession.freeSeats);
}

// The numbers for the report, on stdout and in summary.md, and everything k6 measured in summary.json
export function handleSummary(data) {
  const value = (metric, key) => (data.metrics[metric] ? data.metrics[metric].values[key] : 0);
  const calls = value('http_reqs{name:reserve}', 'count');
  const seconds = (value('reserve_answered_at', 'max') - value('reserve_sent_at', 'min')) / 1000;
  const crossed = [];
  for (const name of Object.keys(data.metrics)) {
    const thresholds = data.metrics[name].thresholds || {};
    for (const expression of Object.keys(thresholds)) {
      if (!thresholds[expression].ok) crossed.push(`\`${name}: ${expression}\``);
    }
  }
  const rows = [
    ['Reserve calls', calls],
    ['Reservations made (201)', value('reservations_made', 'count')],
    ['Reservations on the class session afterwards', value('stored_reservations', 'count')],
    ['Refused: ClassSessionFull', value('refused_class_session_full', 'count')],
    ['Refused: ConcurrentChange', value('refused_concurrent_change', 'count')],
    ['Unexpected answers', value('unexpected_answers', 'count')],
    ['5xx answers to reserve', value('server_errors', 'count')],
    ['p95 of the reserve call (ms)', Math.round(value('http_req_duration{name:reserve}', 'p(95)'))],
    ['Reserve requests per second', seconds > 0 ? (calls / seconds).toFixed(1) : 'not measured'],
  ];
  const report = [
    `### load-test: ${MEMBERS} members reserve ${CAPACITY} seats at the same time`,
    '',
    '| Measure | Value |',
    '|---|---|',
    ...rows.map(([measure, number]) => `| ${measure} | ${number} |`),
    '',
    crossed.length ? `Crossed thresholds: ${crossed.join(', ')}` : 'No threshold was crossed.',
    '',
  ].join('\n');
  return {
    stdout: report,
    'summary.md': report,
    // Without setup_data, which holds the members' tokens
    'summary.json': JSON.stringify(Object.assign({}, data, { setup_data: undefined }), null, 2),
  };
}

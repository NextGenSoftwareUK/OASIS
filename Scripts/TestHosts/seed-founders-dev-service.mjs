// Provision the dedicated Founders development service avatar through WEB4.
// Supply credentials through a protected environment; this script prints only the avatar ID.
const base = 'https://dev.api.web4.oasisomniverse.one/api/avatar/';

function required(name) {
  const value = process.env[name];
  if (!value) throw new Error(`Missing ${name}`);
  return value;
}

async function post(route, body, token) {
  const res = await fetch(new URL(route, base), {
    method: 'POST',
    redirect: 'error',
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: JSON.stringify(body),
    signal: AbortSignal.timeout(120_000),
  });
  const payload = await res.json();
  const result = payload.result;
  if (!res.ok || payload.isError || result?.isError || result?.result == null) {
    throw new Error(`WEB4 ${route} failed (HTTP ${res.status}); inspect the private server logs`);
  }
  return result.result;
}

function isWizard(avatar) {
  return avatar.avatarType?.value === 0 || avatar.avatarType?.value === 'Wizard' ||
    avatar.avatarType?.name === 'Wizard';
}

async function main() {
  const username = required('FOUNDERS_DEV_SERVICE_USERNAME');
  const password = required('FOUNDERS_DEV_SERVICE_PASSWORD');
  const email = required('FOUNDERS_DEV_SERVICE_EMAIL');
  if (!/^founders-dev-service-[a-z0-9-]+$/.test(username) || !email.endsWith('.invalid')) {
    throw new Error('Use a dedicated founders-dev-service-* username and a .invalid address.');
  }

  const operator = await post('authenticate', {
    Username: required('FOUNDERS_DEV_OPERATOR_USERNAME'),
    Password: required('FOUNDERS_DEV_OPERATOR_PASSWORD'),
  });
  if (!isWizard(operator) || !operator.jwtToken) {
    throw new Error('The authenticated development operator must be a Wizard.');
  }

  const account = await post('register', {
    Title: 'Mx', FirstName: 'Founders', LastName: 'Dev Service',
    Email: email, Username: username, Password: password, ConfirmPassword: password,
    AvatarType: 'Wizard', AcceptTerms: true, SuppressVerificationEmail: true,
  }, operator.jwtToken);
  const id = account.id;
  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id) || !isWizard(account)) {
    throw new Error('Registration did not return the dedicated Wizard identity.');
  }
  if (await post(`${id}/verify`, {}, operator.jwtToken) !== true) {
    throw new Error('Administrative verification was not acknowledged.');
  }
  const service = await post('authenticate', { Username: username, Password: password });
  if (service.id !== id || !isWizard(service) || !service.jwtToken) {
    throw new Error('Independent service authentication did not confirm the registered Wizard.');
  }
  console.log(`Verified Founders development service avatar ID: ${id}`);
}

main().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});

import { generateAvatar } from './avatar';
import { Factor, SimUserInput } from './user';

// Mix of names typical for a Gulf workplace. Invented combinations, not real people.
const FIRST = [
  'Ahmed', 'Mohammed', 'Khalid', 'Omar', 'Yousef', 'Hamad', 'Abdullah', 'Faisal', 'Salman', 'Tariq',
  'Fatima', 'Aisha', 'Mariam', 'Noora', 'Hessa', 'Layla', 'Sara', 'Reem', 'Dana', 'Huda',
  'Rajesh', 'Suresh', 'Anil', 'Priya', 'Deepa', 'Imran', 'Bilal', 'Ayesha', 'Ramesh', 'Vijay',
  'Jose', 'Mark', 'Maria', 'Grace', 'Joy', 'John', 'David', 'Emma', 'Peter', 'Anna',
  'Kofi', 'Amara', 'Samir', 'Nadia', 'Karim', 'Yasmin', 'Hassan', 'Rania', 'Ali', 'Zainab'
];
const LAST = [
  'Al-Mansoori', 'Al-Kuwari', 'Al-Thani', 'Al-Marri', 'Al-Sulaiti', 'Al-Hajri', 'Al-Naimi', 'Al-Emadi',
  'Hassan', 'Ibrahim', 'Saleh', 'Khan', 'Ahmed', 'Rahman', 'Kumar', 'Nair', 'Menon', 'Pillai', 'Sharma',
  'Patel', 'Reddy', 'Hussain', 'Santos', 'Reyes', 'Cruz', 'Garcia', 'Mendoza', 'Smith', 'Brown',
  'Wilson', 'Mensah', 'Okafor', 'Haddad', 'Nasser', 'Farouk', 'Aziz'
];

const pick = <T>(list: T[]): T => list[Math.floor(Math.random() * list.length)];
const digits = (n: number) => Array.from({ length: n }, () => Math.floor(Math.random() * 10)).join('');

/** Random employees, not yet activated. User IDs continue from `startId`. */
export function randomUsers(count: number, startId: number, takenNames: Set<string>): SimUserInput[] {
  const year = new Date().getFullYear();
  const out: SimUserInput[] = [];
  for (let i = 0; i < count; i++) {
    let name = '';
    for (let tries = 0; tries < 20; tries++) {
      name = `${pick(FIRST)} ${pick(LAST)}`;
      if (!takenNames.has(name)) break;
    }
    takenNames.add(name);

    const userId = String(startId + i);
    const biometrics: Factor[] = [];
    if (Math.random() < 0.9) biometrics.push('Fingerprint');
    if (Math.random() < 0.7) biometrics.push('Face');
    if (Math.random() < 0.25) biometrics.push('Palm');
    if (Math.random() < 0.08) biometrics.push('Iris');

    out.push({
      userId,
      name,
      cardNumber: Math.random() < 0.8 ? '00' + digits(8) : '',
      password: Math.random() < 0.5 ? digits(4) : '',
      biometrics,
      validUntil: Math.random() < 0.06 ? `${year - 1}-12-31` : '',
      photo: generateAvatar(`${userId}-${name}`),
      active: false
    });
  }
  return out;
}

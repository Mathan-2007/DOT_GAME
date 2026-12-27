import 'dotenv/config';
import { drizzle } from 'drizzle-orm/node-postgres';
import { migrate } from 'drizzle-orm/node-postgres/migrator';
import { Pool } from 'pg';
import { join } from 'path';

export async function runMigrations(url = process.env.DATABASE_URL) {
  const pool = new Pool({ connectionString: url });
  await migrate(drizzle(pool), { migrationsFolder: join(__dirname, '..', '..', 'drizzle') });
  await pool.end();
}

if (require.main === module) {
  runMigrations().then(
    () => console.log('migrations applied'),
    (e) => {
      console.error(e);
      process.exit(1);
    },
  );
}

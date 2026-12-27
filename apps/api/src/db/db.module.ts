import { Global, Module, OnModuleDestroy, Inject } from '@nestjs/common';
import { drizzle, NodePgDatabase } from 'drizzle-orm/node-postgres';
import { Pool } from 'pg';
import * as schema from './schema';

export type DB = NodePgDatabase<typeof schema>;
export const DB_TOKEN = 'DB';
export const POOL_TOKEN = 'PG_POOL';

@Global()
@Module({
  providers: [
    { provide: POOL_TOKEN, useFactory: () => new Pool({ connectionString: process.env.DATABASE_URL, max: 10 }) },
    { provide: DB_TOKEN, inject: [POOL_TOKEN], useFactory: (pool: Pool) => drizzle(pool, { schema }) },
  ],
  exports: [DB_TOKEN, POOL_TOKEN],
})
export class DbModule implements OnModuleDestroy {
  constructor(@Inject(POOL_TOKEN) private pool: Pool) {}
  async onModuleDestroy() {
    await this.pool.end();
  }
}

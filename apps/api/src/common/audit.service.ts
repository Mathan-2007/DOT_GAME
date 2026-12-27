import { Inject, Injectable } from '@nestjs/common';
import { DB, DB_TOKEN } from '../db/db.module';
import { auditLog } from '../db/schema';

@Injectable()
export class AuditService {
  constructor(@Inject(DB_TOKEN) private db: DB) {}
  async log(actorId: string | null, action: string, target?: string, details?: unknown) {
    await this.db.insert(auditLog).values({ actorId, action, target, details: details as any });
  }
}

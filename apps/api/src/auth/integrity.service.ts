import { Injectable, ForbiddenException } from '@nestjs/common';

/**
 * Google Play Integrity check.
 * dev  : always passes (local testing, sideloaded debug builds)
 * prod : TODO Part 4 - decode the token with Google's API
 *        (playintegrity.googleapis.com v1 decodeIntegrityToken) and require
 *        appRecognitionVerdict PLAY_RECOGNIZED (or UNRECOGNIZED_VERSION while
 *        sideloading) and deviceRecognitionVerdict MEETS_DEVICE_INTEGRITY.
 */
@Injectable()
export class IntegrityService {
  async check(token: string | undefined): Promise<void> {
    if ((process.env.INTEGRITY_MODE ?? 'dev') === 'dev') return;
    if (!token) throw new ForbiddenException({ code: 'INTEGRITY_REQUIRED' });
    throw new ForbiddenException({ code: 'INTEGRITY_NOT_CONFIGURED' });
  }
}

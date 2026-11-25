import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, isDevMode, provideBrowserGlobalErrorListeners } from '@angular/core';
import { TitleStrategy, provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { routes } from './app.routes';
import { sessionExpiredInterceptor } from './core/auth.guard';
import { TranslocoHttpLoader } from './core/transloco-loader';
import { TranslatedTitleStrategy } from './core/translated-title.strategy';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    { provide: TitleStrategy, useExisting: TranslatedTitleStrategy },
    // Angular sendet das Cookie XSRF-TOKEN bei eigenen POSTs als Header X-XSRF-TOKEN mit.
    provideHttpClient(withInterceptors([sessionExpiredInterceptor])),
    provideTransloco({
      config: { availableLangs: ['de', 'en'], defaultLang: 'de', reRenderOnLangChange: true, prodMode: !isDevMode() },
      loader: TranslocoHttpLoader,
    }),
  ],
};

/// <reference types="@angular/localize" />

import { Injector, enableProdMode, importProvidersFrom, inject, provideAppInitializer } from '@angular/core';

import { environment } from './environments/environment';
import { BrowserModule, bootstrapApplication } from '@angular/platform-browser';
import { provideAnimations } from '@angular/platform-browser/animations';
import { AppRoutingModule } from './app/app-routing.module';
import { AppComponent } from './app/app.component';
import { FleetService } from './app/core/services/fleet.service';
import { PushService } from './app/core/services/push.service';
import { AccessService } from './app/core/services/access.service';
import { SimApi } from './app/core/services/sim-api.service';
import { loadLanguage } from './app/core/i18n/i18n';

if (environment.production) {
  enableProdMode();
}

// English or Arabic texts (and the page direction) are loaded before the app starts.
loadLanguage().then(() => bootstrapApplication(AppComponent, {
  providers: [
    importProvidersFrom(BrowserModule, AppRoutingModule),
    provideAnimations(),
    // Load the simulator's data from NextIT Bridge first, then start the engines:
    // fleet (reboots), ADMS push (handshake, uploads, heartbeats) and access control.
    provideAppInitializer(async () => {
      const injector = inject(Injector);
      await inject(SimApi).load();
      injector.get(FleetService).start();
      injector.get(PushService).start();
      injector.get(AccessService).start();
    })
  ]
})).catch((err) => console.error(err));

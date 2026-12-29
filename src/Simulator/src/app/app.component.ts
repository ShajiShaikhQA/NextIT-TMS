// Angular Import
import { Component, OnInit, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { NavigationEnd, Router, RouterModule } from '@angular/router';

// project import
import { SpinnerComponent } from './theme/shared/components/spinner/spinner.component';
import { SimApi } from './core/services/sim-api.service';
import { ProtocolSettingsStore } from './core/services/protocol-settings.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

@Component({
  selector: 'app-root',
  imports: [RouterModule, SpinnerComponent, DatePipe, TranslatePipe],
  templateUrl: './app.component.html',
  styleUrls: ['./app.component.scss']
})
export class AppComponent implements OnInit {
  private router = inject(Router);
  protected readonly api = inject(SimApi);
  protected readonly protocol = inject(ProtocolSettingsStore);

  // life cycle event
  ngOnInit() {
    this.router.events.subscribe((evt) => {
      if (!(evt instanceof NavigationEnd)) {
        return;
      }
      window.scrollTo(0, 0);
    });
  }
}

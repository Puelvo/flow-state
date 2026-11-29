-- Flow State: hayvanlara verilen isimler.
-- Supabase panelinde SQL Editor'e yapıştırıp bir kez çalıştırın (zoo.sql'den sonra).
-- animal_key: "zebra" ya da nadir dostta "golden:zebra", "baby:lion".
-- Boş name: kullanıcı ilk ada döndü (silme yerine boş ad, diğer cihazlara da yansısın diye).

create table if not exists public.animal_names (
  user_id    uuid        not null default auth.uid() references auth.users(id) on delete cascade,
  animal_key text        not null check (char_length(animal_key) between 1 and 64),
  name       text        not null default '' check (char_length(name) <= 32),
  updated_at timestamptz not null default now(),
  synced_at  timestamptz not null default now(),
  primary key (user_id, animal_key)
);

-- synced_at: her yazımda sunucu saatiyle güncellenir (zoo.sql'deki fonksiyon).
drop trigger if exists animal_names_synced_at on public.animal_names;
create trigger animal_names_synced_at before insert or update on public.animal_names
  for each row execute function public.zoo_touch_synced_at();

create index if not exists animal_names_user_synced on public.animal_names (user_id, synced_at);

alter table public.animal_names enable row level security;

drop policy if exists "animal_names: kendi satirlarim" on public.animal_names;
create policy "animal_names: kendi satirlarim" on public.animal_names
  for all to authenticated
  using (user_id = auth.uid())
  with check (user_id = auth.uid());

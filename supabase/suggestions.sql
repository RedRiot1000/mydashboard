-- =====================================================================================
-- MyDashboard : « Suggestions » (idées d'amélioration des potes, votes, commentaires)
-- À coller une seule fois dans Supabase : SQL Editor → New query → coller → Run.
-- Peut être relancé sans rien casser.
--
-- Sécurité :
--  - la clé « publishable » (publique, rangée dans MyDashboard) ne touche à AUCUNE table
--    directement : elle ne peut qu'appeler les fonctions ci-dessous (lire, proposer,
--    commenter, voter, retirer sa propre idée tant qu'elle est « nouvelle ») ;
--  - qui a écrit / voté est repéré par un identifiant secret propre à chaque PC, jamais
--    renvoyé : personne ne peut voter ou supprimer à la place d'un autre ;
--  - changer un statut, répondre en admin, supprimer : seulement avec la clé « secret »,
--    qui reste sur le PC de l'admin.
-- =====================================================================================

create table if not exists public.suggestions (
  id          bigint generated always as identity primary key,
  created_at  timestamptz not null default now(),
  updated_at  timestamptz not null default now(),
  author      text not null check (char_length(author) between 1 and 40),
  author_id   uuid not null,
  kind        text not null default 'idee' check (kind in ('idee', 'amelioration', 'bug')),
  module      text not null default '' check (char_length(module) <= 60),
  title       text not null check (char_length(title) between 3 and 120),
  body        text not null default '' check (char_length(body) <= 4000),
  -- seulement le nom fabriqué par l'appli : 32 chiffres hexadécimaux + .jpg ou .png
  image       text check (image is null or image ~ '^[0-9a-f]{32}\.(jpg|png)$'),
  status      text not null default 'nouvelle' check (status in ('nouvelle', 'etude', 'prevue', 'faite', 'refusee')),
  version     text not null default '' check (char_length(version) <= 20),
  admin_note  text not null default '' check (char_length(admin_note) <= 1000)
);

create table if not exists public.votes (
  suggestion_id bigint not null references public.suggestions(id) on delete cascade,
  voter_id      uuid not null,
  created_at    timestamptz not null default now(),
  primary key (suggestion_id, voter_id)
);

create table if not exists public.comments (
  id            bigint generated always as identity primary key,
  suggestion_id bigint not null references public.suggestions(id) on delete cascade,
  created_at    timestamptz not null default now(),
  author        text not null check (char_length(author) between 1 and 40),
  author_id     uuid,
  is_admin      boolean not null default false,
  body          text not null check (char_length(body) between 1 and 2000)
);

create index if not exists comments_suggestion on public.comments (suggestion_id);

-- Aucune lecture / écriture directe pour les clés publiques : tout passe par les fonctions.
alter table public.suggestions enable row level security;
alter table public.votes       enable row level security;
alter table public.comments    enable row level security;
revoke all on public.suggestions, public.votes, public.comments from anon, authenticated;

-- ------------------------------------------------------------------ lire

create or replace function public.list_suggestions(viewer uuid)
returns table (
  id bigint, created_at timestamptz, updated_at timestamptz, author text, kind text, module text,
  title text, body text, image text, status text, version text, admin_note text,
  votes integer, comments integer, last_comment timestamptz, voted boolean, mine boolean)
language sql stable security definer set search_path = public as $$
  select s.id, s.created_at, s.updated_at, s.author, s.kind, s.module,
         s.title, s.body, s.image, s.status, s.version, s.admin_note,
         (select count(*) from votes v where v.suggestion_id = s.id)::int,
         (select count(*) from comments c where c.suggestion_id = s.id)::int,
         (select max(c.created_at) from comments c where c.suggestion_id = s.id),
         exists (select 1 from votes v where v.suggestion_id = s.id and v.voter_id = viewer),
         s.author_id = viewer
  from suggestions s
  order by s.created_at desc
  limit 500;
$$;

create or replace function public.list_comments(sid bigint, viewer uuid)
returns table (id bigint, created_at timestamptz, author text, is_admin boolean, body text, mine boolean)
language sql stable security definer set search_path = public as $$
  select c.id, c.created_at, c.author, c.is_admin, c.body, c.author_id = viewer
  from comments c where c.suggestion_id = sid
  order by c.created_at;
$$;

-- ------------------------------------------------------------------ écrire

create or replace function public.add_suggestion(p_author text, p_author_id uuid, p_kind text, p_module text, p_title text, p_body text, p_image text)
returns bigint
language plpgsql security definer set search_path = public as $$
declare new_id bigint;
begin
  if (select count(*) from suggestions where author_id = p_author_id and created_at > now() - interval '1 hour') >= 10 then
    raise exception 'Trop de suggestions d''un coup : réessaie dans une heure.';
  end if;
  insert into suggestions (author, author_id, kind, module, title, body, image)
  values (btrim(p_author), p_author_id, p_kind, coalesce(p_module, ''), btrim(p_title), coalesce(p_body, ''), nullif(p_image, ''))
  returning suggestions.id into new_id;
  -- on vote d'office pour sa propre idée
  insert into votes (suggestion_id, voter_id) values (new_id, p_author_id) on conflict do nothing;
  return new_id;
end $$;

create or replace function public.add_comment(sid bigint, p_author text, p_author_id uuid, p_body text)
returns bigint
language plpgsql security definer set search_path = public as $$
declare new_id bigint;
begin
  if (select count(*) from comments where author_id = p_author_id and created_at > now() - interval '1 hour') >= 40 then
    raise exception 'Trop de commentaires d''un coup : réessaie dans une heure.';
  end if;
  insert into comments (suggestion_id, author, author_id, body) values (sid, btrim(p_author), p_author_id, btrim(p_body))
  returning comments.id into new_id;
  update suggestions set updated_at = now() where suggestions.id = sid;
  return new_id;
end $$;

-- renvoie true si on vote maintenant pour l'idée, false si le vote vient d'être retiré
create or replace function public.toggle_vote(sid bigint, voter uuid)
returns boolean
language plpgsql security definer set search_path = public as $$
begin
  if exists (select 1 from votes where suggestion_id = sid and voter_id = voter) then
    delete from votes where suggestion_id = sid and voter_id = voter;
    return false;
  end if;
  insert into votes (suggestion_id, voter_id) values (sid, voter);
  return true;
end $$;

-- l'auteur peut retirer son idée tant que l'admin ne l'a pas encore traitée
create or replace function public.delete_own_suggestion(sid bigint, p_author_id uuid)
returns boolean
language plpgsql security definer set search_path = public as $$
begin
  delete from suggestions where id = sid and author_id = p_author_id and status = 'nouvelle';
  return found;
end $$;

-- l'auteur peut retirer son propre commentaire
create or replace function public.delete_own_comment(cid bigint, p_author_id uuid)
returns boolean
language plpgsql security definer set search_path = public as $$
begin
  delete from comments where id = cid and author_id = p_author_id and not is_admin;
  return found;
end $$;

revoke execute on function public.list_suggestions(uuid), public.list_comments(bigint, uuid),
  public.add_suggestion(text, uuid, text, text, text, text, text), public.add_comment(bigint, text, uuid, text),
  public.toggle_vote(bigint, uuid), public.delete_own_suggestion(bigint, uuid), public.delete_own_comment(bigint, uuid) from public;
grant execute on function public.list_suggestions(uuid), public.list_comments(bigint, uuid),
  public.add_suggestion(text, uuid, text, text, text, text, text), public.add_comment(bigint, text, uuid, text),
  public.toggle_vote(bigint, uuid), public.delete_own_suggestion(bigint, uuid), public.delete_own_comment(bigint, uuid) to anon, authenticated;

-- ------------------------------------------------------------------ captures d'écran

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('captures', 'captures', true, 2097152, array['image/jpeg', 'image/png'])
on conflict (id) do update set public = true, file_size_limit = 2097152, allowed_mime_types = array['image/jpeg', 'image/png'];

drop policy if exists "suggestions : envoi de captures" on storage.objects;
create policy "suggestions : envoi de captures" on storage.objects
  for insert to anon, authenticated
  with check (bucket_id = 'captures' and name ~ '^[0-9a-f]{32}\.(jpg|png)$');

import argparse
import sqlite3
from pathlib import Path


parser = argparse.ArgumentParser(description="Show game visits from the server's local SQLite file.")
parser.add_argument("database", nargs="?", type=Path, default=Path("data/visits.db"))
database = parser.parse_args().database
if not database.is_file():
    parser.exit(message=f"No visits database at {database}. It is created on the first recorded visit.\n")

with sqlite3.connect(database.resolve().as_uri() + "?mode=ro", uri=True) as connection:
    title, played = connection.execute(
        "SELECT COUNT(title_viewed_at), COUNT(first_block_at) FROM game_visits"
    ).fetchone()
    print(f"Title viewed: {title} sessions | First block placed: {played} sessions")
    for day, title, played in connection.execute("""
        WITH events AS (
            SELECT title_viewed_at AS occurred_at, 1 AS title, 0 AS played FROM game_visits
            UNION ALL
            SELECT first_block_at, 0, 1 FROM game_visits
        )
        SELECT date(occurred_at, 'unixepoch', 'localtime') AS day, SUM(title), SUM(played)
        FROM events
        WHERE occurred_at IS NOT NULL
        GROUP BY day
        ORDER BY day DESC
        LIMIT 14
    """):
        print(f"{day}: {title} title views, {played} first blocks")
    for location, title, played in connection.execute("""
        SELECT COALESCE(subdivision, country, 'Unknown') AS region,
               COUNT(title_viewed_at), COUNT(first_block_at)
        FROM game_visits
        GROUP BY region
        ORDER BY COUNT(*) DESC, region
    """):
        print(f"{location}: {title} title views, {played} first blocks")
    print("IP geolocation data: DB-IP.com (https://db-ip.com), CC BY 4.0")

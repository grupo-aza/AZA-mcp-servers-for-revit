import { Database } from "bun:sqlite";
import fs from "fs";
import path from "path";
import { getAppDataDirectory } from "../utils/appData.js";

let connection: Database | undefined;

/**
 * Opened on first use, so a database problem only affects the storage tools and not the
 * whole server. The file lives in the user's app data: inside a standalone executable the
 * source folder is virtual and nothing can be written next to it.
 */
export function getDb(): Database {
  if (!connection) {
    const directory = getAppDataDirectory();
    fs.mkdirSync(directory, { recursive: true });

    const db = new Database(path.join(directory, "revit-data.db"), { create: true });
    // Several AI clients can each run a server against the same file.
    db.exec("PRAGMA busy_timeout = 5000");
    db.exec("PRAGMA foreign_keys = ON");
    initializeDatabase(db);
    connection = db;
  }
  return connection;
}

function initializeDatabase(db: Database) {
  // Create projects table
  db.exec(`
    CREATE TABLE IF NOT EXISTS projects (
      id INTEGER PRIMARY KEY AUTOINCREMENT,
      project_name TEXT NOT NULL,
      project_path TEXT,
      project_number TEXT,
      project_address TEXT,
      client_name TEXT,
      project_status TEXT,
      author TEXT,
      timestamp INTEGER NOT NULL,
      last_updated INTEGER NOT NULL,
      metadata TEXT
    )
  `);

  // Create rooms table
  db.exec(`
    CREATE TABLE IF NOT EXISTS rooms (
      id INTEGER PRIMARY KEY AUTOINCREMENT,
      project_id INTEGER NOT NULL,
      room_id TEXT NOT NULL,
      room_name TEXT,
      room_number TEXT,
      department TEXT,
      level TEXT,
      area REAL,
      perimeter REAL,
      occupancy TEXT,
      comments TEXT,
      timestamp INTEGER NOT NULL,
      metadata TEXT,
      FOREIGN KEY (project_id) REFERENCES projects(id) ON DELETE CASCADE,
      UNIQUE(project_id, room_id)
    )
  `);

  // Create index for faster queries
  db.exec(`
    CREATE INDEX IF NOT EXISTS idx_projects_name ON projects(project_name);
    CREATE INDEX IF NOT EXISTS idx_projects_timestamp ON projects(timestamp);
    CREATE INDEX IF NOT EXISTS idx_rooms_project_id ON rooms(project_id);
    CREATE INDEX IF NOT EXISTS idx_rooms_room_number ON rooms(room_number);
  `);
}
